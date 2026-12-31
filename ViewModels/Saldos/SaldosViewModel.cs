using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Saldos;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Abonos;
using NovaCoreESDM.Services.Saldos;

namespace NovaCoreESDM.ViewModels.Saldos;

/// <summary>
/// Saldos de clientes (Ctrl+F7): buscar al cliente → ver su saldo e
/// historial → depositar (cualquier forma de pago) o devolverle en
/// efectivo con un supervisor. El saldo se usa en el cobro («Saldo»).
/// </summary>
public partial class SaldosViewModel : ViewModelBase
{
    private readonly SaldosService _servicio = new();
    private readonly AbonosService _abonos = new();
    private CancellationTokenSource? _busqueda;

    /// <summary>Mismo uuid mientras no cambie el depósito: un reintento no lo duplica.</summary>
    private string _uuidDeposito = Guid.NewGuid().ToString();

    public ObservableCollection<ClienteSaldo> Resultados { get; } = new();
    public ObservableCollection<ClienteSaldo> ConSaldo { get; } = new();
    public ObservableCollection<MovimientoSaldo> Movimientos { get; } = new();
    public ObservableCollection<DepositoSaldo> DepositosTurno { get; } = new();

    public Action? EnfocarMonto { get; set; }
    public Action? EnfocarBusqueda { get; set; }

    /// <summary>«¿Estás seguro?»: título, renglones y aviso → true = confirmar.</summary>
    public Func<string, string, string?, Task<bool>>? SolicitarConfirmacion { get; set; }

    /// <summary>Ventana de devolución: cliente, saldo y la función que registra (null = ok, texto = error).</summary>
    public Func<string, decimal, Func<decimal, string, string, string, Task<string?>>, Task<DevolucionSaldo?>>? SolicitarDevolucion { get; set; }

    public Func<DepositoSaldo, Task<bool>>? ImprimirDeposito { get; set; }

    /// <summary>Tarjeta: revisar tipo, autorización y cliente (importe, esDébito, referencia, cliente).</summary>
    public Func<decimal, bool, string, string, Task<bool>>? SolicitarRevisionTarjeta { get; set; }
    public Func<DevolucionSaldo, Task<bool>>? ImprimirDevolucion { get; set; }

    /// <summary>Cliente con crédito activo: abre Abono a crédito con este cliente (id, nombre).</summary>
    public Func<int, string, Task>? IrACredito { get; set; }


    // ---------------- Búsqueda ----------------

    [ObservableProperty]
    private string textoBusqueda = string.Empty;

    [ObservableProperty]
    private ClienteSaldo? resultadoSeleccionado;

    [ObservableProperty]
    private string textoEstadoBusqueda = "Escribe nombre, RFC, teléfono o código del cliente.";

    public bool HayConSaldo => ConSaldo.Count > 0;

    public bool MostrarConSaldo => Resultados.Count == 0 && HayConSaldo && string.IsNullOrWhiteSpace(TextoBusqueda);

    public bool MostrarBienvenida => Resultados.Count == 0 && !HayConSaldo && string.IsNullOrWhiteSpace(TextoBusqueda);


    // ---------------- Cliente ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayCliente), nameof(SinCliente), nameof(NombreCliente), nameof(DetalleCliente),
        nameof(TextoSaldo), nameof(TieneSaldo), nameof(HayPendiente), nameof(TextoPendiente), nameof(PuedeDevolver))]
    private EstadoSaldoCliente? estado;

    public bool HayCliente => Estado?.Cliente is not null;
    public bool SinCliente => !HayCliente;

    public string NombreCliente => Estado?.Cliente?.TextoNombre ?? "Busca al cliente";
    public string DetalleCliente => Estado?.Cliente?.TextoDetalle ?? string.Empty;

    public decimal Saldo => Estado?.Saldo ?? 0m;
    public bool TieneSaldo => Saldo > 0;
    public string TextoSaldo => $"${Saldo:N2}";

    public bool HayPendiente => Estado?.SaldoPendiente > 0;
    public string TextoPendiente => HayPendiente
        ? $"${Estado!.SaldoPendiente:N2} por transferencia, cheque o depósito esperando validación. Se podrán usar cuando se validen."
        : string.Empty;

    public bool HayMovimientos => Movimientos.Count > 0;
    public bool SinMovimientos => Movimientos.Count == 0;

    public bool PuedeDevolver => TieneSaldo && !EstaCargando && PosSession.TieneTurnoActivo;

    /// <summary>
    /// Con crédito activo no se reciben abonos a monedero: van a Abono a crédito
    /// (31/12/2026). El servidor también lo rechaza (CLIENTE_CON_CREDITO).
    /// La devolución de un saldo que ya tiene sí se permite.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeDepositar))]
    private bool conCreditoActivo;

    public const string TextoConCreditoActivo =
        "Este cliente tiene crédito activo. Regístralo en Abono a crédito.";

    [RelayCommand]
    private async Task IrACreditoAsync()
    {
        if (Estado?.Cliente is { } c && IrACredito is not null)
            await IrACredito(c.Id, NombreCliente);
    }


    // ---------------- Depósito ----------------

    [ObservableProperty]
    private string textoMonto = string.Empty;

    public IReadOnlyList<FormaPagoSaldo> FormasPago => FormaPagoSaldo.Todas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PideReferencia), nameof(QuedaPendiente))]
    private FormaPagoSaldo formaPago = FormaPagoSaldo.Todas[0];

    public bool PideReferencia => FormaPago.RequiereReferencia;
    public bool QuedaPendiente => FormaPago.QuedaPendiente;

    [ObservableProperty]
    private string referencia = string.Empty;

    [ObservableProperty]
    private string observaciones = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoMontoDeposito), nameof(TextoSaldoNuevo), nameof(PuedeDepositar), nameof(TextoBotonDepositar))]
    private decimal monto;

    public string TextoMontoDeposito => $"${Monto:N2}";

    public string TextoSaldoNuevo => QuedaPendiente
        ? $"${Saldo:N2} (sube a ${Saldo + Monto:N2} al validarse)"
        : $"${Saldo + Monto:N2}";

    public string TextoBotonDepositar => Monto > 0 ? $"Depositar ${Monto:N2}  (F10)" : "Depositar  (F10)";


    // ---------------- Estado ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeDepositar), nameof(PuedeDevolver))]
    private bool estaCargando;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    private string mensajeExito = string.Empty;

    public bool PuedeDepositar => HayCliente && !ConCreditoActivo && !EstaCargando && Monto > 0;

    public bool HayDepositosTurno => DepositosTurno.Count > 0;

    public string TextoTotalTurno =>
        $"{DepositosTurno.Count} depósito(s) · ${DepositosTurno.Sum(d => d.Monto):N2}";


    // =========================================================
    // AL ENTRAR
    // =========================================================

    public SaldosViewModel()
    {
        Resultados.CollectionChanged += ListasCambiaron;
        ConSaldo.CollectionChanged += ListasCambiaron;
        Movimientos.CollectionChanged += ListasCambiaron;
        DepositosTurno.CollectionChanged += ListasCambiaron;
    }


    public async Task IniciarAsync()
    {
        await Task.WhenAll(CargarConSaldoAsync(), CargarDepositosTurnoAsync());

        if (!HayCliente)
            EnfocarBusqueda?.Invoke();
    }


    private void ListasCambiaron(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HayConSaldo));
        OnPropertyChanged(nameof(MostrarConSaldo));
        OnPropertyChanged(nameof(MostrarBienvenida));
        OnPropertyChanged(nameof(HayMovimientos));
        OnPropertyChanged(nameof(SinMovimientos));
        OnPropertyChanged(nameof(HayDepositosTurno));
        OnPropertyChanged(nameof(TextoTotalTurno));
    }


    private async Task CargarConSaldoAsync()
    {
        var r = await _servicio.BuscarClientesAsync(string.Empty);
        ConSaldo.Clear();

        if (r.Ok)
            foreach (var c in (r.Data ?? new()).Where(c => c.TieneSaldo || c.TienePendiente))
                ConSaldo.Add(c);
    }


    [RelayCommand]
    public async Task CargarDepositosTurnoAsync()
    {
        if (!PosSession.TieneTurnoActivo)
            return;

        var r = await _servicio.DepositosDelTurnoAsync(PosSession.IdTurno);
        DepositosTurno.Clear();

        if (r.Ok)
            foreach (var d in r.Data ?? new())
                DepositosTurno.Add(d);
    }


    [RelayCommand]
    private async Task ReimprimirDepositoAsync(DepositoSaldo? deposito)
    {
        if (deposito is null || ImprimirDeposito is null)
            return;

        if (!await ImprimirDeposito(deposito))
            MensajeError = "No se pudo imprimir el comprobante. Revisa la impresora.";
    }


    // =========================================================
    // BÚSQUEDA (se completa sola mientras escribe)
    // =========================================================

    partial void OnTextoBusquedaChanged(string value)
    {
        OnPropertyChanged(nameof(MostrarConSaldo));
        OnPropertyChanged(nameof(MostrarBienvenida));

        _busqueda?.Cancel();
        _busqueda = new CancellationTokenSource();
        var token = _busqueda.Token;
        var texto = value.Trim();

        if (texto.Length < 2)
        {
            Resultados.Clear();
            TextoEstadoBusqueda = "Escribe nombre, RFC, teléfono o código del cliente.";
            return;
        }

        _ = BuscarAsync(texto, token);
    }


    private async Task BuscarAsync(string texto, CancellationToken token)
    {
        try
        {
            await Task.Delay(250, token);
            TextoEstadoBusqueda = "Buscando…";

            var respuesta = await _servicio.BuscarClientesAsync(texto);
            if (token.IsCancellationRequested)
                return;

            Resultados.Clear();

            if (!respuesta.Ok)
            {
                TextoEstadoBusqueda = respuesta.Msg ?? "No fue posible buscar.";
                return;
            }

            foreach (var cliente in respuesta.Data ?? new())
                Resultados.Add(cliente);

            ResultadoSeleccionado = Resultados.FirstOrDefault();
            TextoEstadoBusqueda = Resultados.Count == 0
                ? "No se encontró ningún cliente. Prueba con otra parte del nombre, el RFC o el teléfono."
                : "↑ ↓ para elegir · Enter para abrirlo";
        }
        catch (TaskCanceledException)
        {
        }
    }


    [RelayCommand]
    public async Task AbrirClienteAsync(ClienteSaldo? cliente)
    {
        cliente ??= ResultadoSeleccionado;
        if (cliente is null)
            return;

        MensajeError = string.Empty;
        MensajeExito = string.Empty;
        EstaCargando = true;

        try
        {
            if (!await RefrescarAsync(cliente.Id))
                return;

            LimpiarCaptura();
            EnfocarMonto?.Invoke();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    /// <summary>Abre un cliente por id (al venir de Abono a crédito).</summary>
    public Task AbrirClientePorIdAsync(int idCliente, string nombre) =>
        AbrirClienteAsync(new ClienteSaldo { Id = idCliente, Nombre = nombre });


    /// <summary>Vuelve a leer saldo e historial. false = no se pudo.</summary>
    private async Task<bool> RefrescarAsync(int idCliente)
    {
        var respuesta = await _servicio.EstadoAsync(idCliente);

        if (!respuesta.Ok || respuesta.Data is null)
        {
            MensajeError = respuesta.Msg ?? "No fue posible consultar el saldo del cliente.";
            return false;
        }

        var mismoCliente = Estado?.Cliente?.Id == idCliente;
        CargarEstado(respuesta.Data);
        ConCreditoActivo = await TieneCreditoActivoAsync(respuesta.Data, idCliente, mismoCliente ? ConCreditoActivo : null);
        return true;
    }


    /// <summary>
    /// ¿Tiene crédito activo? Lo dice el servidor en el estado del saldo; uno
    /// anterior no lo manda y se pregunta al estado de cuenta de abonos
    /// (tiene_linea). Sin respuesta no se bloquea: el servidor decide.
    /// </summary>
    private async Task<bool> TieneCreditoActivoAsync(EstadoSaldoCliente estado, int idCliente, bool? anterior)
    {
        if ((estado.TieneCreditoActivo ?? estado.Cliente?.TieneCreditoActivo) is bool delServidor)
            return delServidor;

        if (anterior is bool yaSabido)
            return yaSabido;

        var cuenta = await _abonos.EstadoCuentaAsync(idCliente);
        if (cuenta.Ok && cuenta.Data is { } c)
            return c.Cliente?.TieneCreditoActivo == true;

        return false;
    }


    private void CargarEstado(EstadoSaldoCliente estado)
    {
        estado.Cliente ??= new ClienteSaldo();
        estado.Cliente.Saldo = estado.Saldo;

        Movimientos.Clear();
        foreach (var m in estado.Movimientos)
            Movimientos.Add(m);

        Estado = estado;
        OnPropertyChanged(nameof(Saldo));
        OnPropertyChanged(nameof(TextoSaldoNuevo));
    }


    [RelayCommand]
    private void CambiarCliente()
    {
        Estado = null;
        ConCreditoActivo = false;
        Movimientos.Clear();
        MensajeError = string.Empty;
        MensajeExito = string.Empty;
        LimpiarCaptura();
        EnfocarBusqueda?.Invoke();
    }


    private void LimpiarCaptura()
    {
        TextoMonto = string.Empty;
        Referencia = string.Empty;
        Observaciones = string.Empty;
        FormaPago = FormaPagoSaldo.Todas[0];
        _uuidDeposito = Guid.NewGuid().ToString();
    }


    // =========================================================
    // DEPÓSITO
    // =========================================================

    partial void OnTextoMontoChanged(string value)
    {
        Monto = LeerMonto(value) ?? 0m;
        _uuidDeposito = Guid.NewGuid().ToString();
    }

    partial void OnFormaPagoChanged(FormaPagoSaldo value)
    {
        _uuidDeposito = Guid.NewGuid().ToString();
        OnPropertyChanged(nameof(TextoSaldoNuevo));
    }

    [RelayCommand]
    private void ElegirFormaPago(FormaPagoSaldo? forma)
    {
        if (forma is not null)
            FormaPago = forma;
    }

    /// <summary>Botones de monto rápido ($500, $1,000…).</summary>
    [RelayCommand]
    private void MontoRapido(string? cantidad)
    {
        if (decimal.TryParse(cantidad, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor))
            TextoMonto = valor.ToString("N2", CultureInfo.InvariantCulture);
        EnfocarMonto?.Invoke();
    }


    [RelayCommand]
    public async Task DepositarAsync()
    {
        if (!PuedeDepositar || Estado?.Cliente is null)
            return;

        MensajeError = string.Empty;
        MensajeExito = string.Empty;

        if (ConCreditoActivo)
        {
            MensajeError = TextoConCreditoActivo;
            return;
        }

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para recibir depósitos.";
            return;
        }

        if (PideReferencia && string.IsNullOrWhiteSpace(Referencia))
        {
            MensajeError = $"Escribe la referencia o folio del pago ({FormaPago.Texto}).";
            return;
        }

        // Tarjeta: primero se revisan los datos del voucher.
        if (FormaPago.Clave is "04" or "28" && SolicitarRevisionTarjeta is not null &&
            !await SolicitarRevisionTarjeta(Monto, FormaPago.Clave == "28", Referencia?.Trim() ?? string.Empty, NombreCliente))
            return;

        if (SolicitarConfirmacion is not null)
        {
            var renglones = string.Join(Environment.NewLine, new[]
            {
                $"Cliente: {NombreCliente}",
                $"Deposita: ${Monto:N2} en {FormaPago.Texto}" + (string.IsNullOrWhiteSpace(Referencia) ? string.Empty : $" · Ref. {Referencia.Trim()}"),
                $"Saldo actual: ${Saldo:N2}",
                $"Saldo nuevo: {TextoSaldoNuevo}"
            });

            var aviso = QuedaPendiente
                ? "Transferencia, cheque o depósito: el saldo se podrá usar cuando se valide el pago."
                : null;

            if (!await SolicitarConfirmacion("¿Registrar el depósito?", renglones, aviso))
                return;
        }

        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.DepositarAsync(new DepositarSaldoRequest
            {
                UuidOperacion = _uuidDeposito,
                IdCliente = Estado.Cliente.Id,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                Monto = Monto,
                FormaPagoSat = FormaPago.Clave,
                TipoTransferencia = FormaPago.TipoTransferencia,
                Referencia = string.IsNullOrWhiteSpace(Referencia) ? null : Referencia.Trim(),
                Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim()
            });

            if (!respuesta.Ok || respuesta.Data is null)
            {
                MensajeError = respuesta.Msg ?? "No fue posible registrar el depósito.";
                return;
            }

            var deposito = respuesta.Data;
            deposito.Caja ??= new CajaComprobanteSaldo { Codigo = PosSession.CodigoCaja };
            deposito.Cajero ??= PosSession.NombreUsuario;
            deposito.Cliente ??= new ClienteComprobanteSaldo { Id = Estado.Cliente.Id, Nombre = Estado.Cliente.Nombre, Rfc = Estado.Cliente.Rfc };
            deposito.FormaPagoSat ??= FormaPago.Clave;
            if (FormaPago.EsDeposito)
                deposito.TipoTransferencia ??= FormaPago.TipoTransferencia;

            MensajeExito = deposito.EsPendienteValidacion
                ? $"Depósito {deposito.TextoFolio} por ${deposito.Monto:N2} recibido. Se podrá usar cuando se valide la {FormaPago.Texto.ToLowerInvariant()}."
                : $"Depósito {deposito.TextoFolio} por ${deposito.Monto:N2} registrado. Saldo del cliente: ${deposito.SaldoNuevo:N2}.";

            if (ImprimirDeposito is not null && !await ImprimirDeposito(deposito))
                MensajeExito += " No se pudo imprimir: reimprímelo desde «Depósitos del turno».";

            await RefrescarAsync(Estado.Cliente.Id);
            LimpiarCaptura();
            await Task.WhenAll(CargarDepositosTurnoAsync(), CargarConSaldoAsync());
            EnfocarMonto?.Invoke();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    // =========================================================
    // DEVOLUCIÓN EN EFECTIVO (supervisor distinto del cajero)
    // =========================================================

    [RelayCommand]
    private async Task DevolverAsync()
    {
        if (!PuedeDevolver || Estado?.Cliente is null || SolicitarDevolucion is null)
            return;

        MensajeError = string.Empty;
        MensajeExito = string.Empty;

        var idCliente = Estado.Cliente.Id;

        async Task<string?> Registrar(decimal monto, string motivo, string usuario, string password)
        {
            // Un intento sin respuesta (tiempo agotado / sin conexión) pudo quedar
            // registrado: se reintenta con el mismo uuid (el servidor no lo duplica).
            // Otro cliente, monto o supervisor es otra operación.
            var previo = _devolucionSinConfirmar;
            var uuid =
                previo is not null &&
                previo.Value.IdCliente == idCliente &&
                previo.Value.Monto == monto &&
                string.Equals(previo.Value.Supervisor, usuario.Trim(), StringComparison.OrdinalIgnoreCase)
                    ? previo.Value.Uuid
                    : Guid.NewGuid().ToString();

            var r = await _servicio.DevolverAsync(new DevolverSaldoRequest
            {
                UuidOperacion = uuid,
                IdCliente = idCliente,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                Monto = monto,
                Motivo = motivo,
                SupervisorUsuario = usuario,
                SupervisorPassword = password
            });

            if (r.Ok && r.Data is not null)
            {
                _devolucionSinConfirmar = null;
                _ultimaDevolucion = r.Data;
                return null;
            }

            // Sin respuesta: se guarda para reintentar igual. Rechazo del
            // servidor: el siguiente intento es otra operación.
            _devolucionSinConfirmar = r.Codigo == NovaCoreESDM.Services.Saldos.SaldosService.SinRespuesta
                ? (idCliente, monto, usuario.Trim(), uuid)
                : null;

            return r.Msg ?? "No fue posible registrar la devolución.";
        }

        _ultimaDevolucion = null;
        var devolucion = await SolicitarDevolucion(NombreCliente, Saldo, Registrar) ?? _ultimaDevolucion;

        if (devolucion is null)
            return;

        devolucion.Caja ??= new CajaComprobanteSaldo { Codigo = PosSession.CodigoCaja };
        devolucion.Cajero ??= PosSession.NombreUsuario;
        devolucion.Cliente ??= new ClienteComprobanteSaldo { Id = idCliente, Nombre = Estado.Cliente.Nombre, Rfc = Estado.Cliente.Rfc };

        MensajeExito = $"Devolución {devolucion.TextoFolio}: entrega ${devolucion.Monto:N2} en efectivo al cliente. Saldo que le queda: ${devolucion.SaldoNuevo:N2}.";

        if (ImprimirDevolucion is not null && !await ImprimirDevolucion(devolucion))
            MensajeExito += " No se pudo imprimir el comprobante.";

        await RefrescarAsync(idCliente);
        await CargarConSaldoAsync();
    }

    private DevolucionSaldo? _ultimaDevolucion;

    /// <summary>Última devolución enviada sin respuesta del servidor (para reintentar con el mismo uuid).</summary>
    private (int IdCliente, decimal Monto, string Supervisor, string Uuid)? _devolucionSinConfirmar;


    /// <summary>«1,500.50», «1500.5» o «$1,500».</summary>
    public static decimal? LeerMonto(string? texto)
    {
        var limpio = (texto ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) && valor > 0
            ? Math.Round(valor, 2)
            : null;
    }
}
