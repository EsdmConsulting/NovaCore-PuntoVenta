using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Abonos;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Abonos;

namespace NovaCoreESDM.ViewModels.Abonos;

/// <summary>
/// Abono a crédito (F7): buscar cliente con adeudo → estado de cuenta →
/// monto (FIFO automático o notas marcadas con espacio) → forma de pago →
/// confirmar. El reparto que se ve es una vista previa; el servidor aplica
/// el definitivo dentro de una transacción.
/// </summary>
public partial class AbonoCreditoViewModel : ViewModelBase
{
    private readonly AbonosService _servicio = new();
    private CancellationTokenSource? _busqueda;

    /// <summary>Mismo uuid mientras no cambie el abono: un reintento no lo duplica.</summary>
    private string _uuidOperacion = Guid.NewGuid().ToString();

    /// <summary>
    /// Abono enviado cuyo resultado no llegó (tiempo agotado o se cayó la conexión): el servidor pudo
    /// aplicarlo. Se conserva aunque el cajero cambie de cliente o salga de la pantalla; mientras sea el
    /// mismo cliente, monto y forma de pago se reusa su uuid_operacion (el servidor no lo aplica dos veces).
    /// </summary>
    private sealed record AbonoPendiente(string Uuid, int IdTurno, int IdCliente, decimal Monto, FormaPagoAbono Forma, bool Manual);

    private AbonoPendiente? _pendiente;

    public ObservableCollection<ClienteConAdeudo> Sugeridos { get; } = new();

    /// <summary>Abonos recibidos en este turno (para revisar y reimprimir).</summary>
    public ObservableCollection<AbonoRegistrado> AbonosTurno { get; } = new();

    public bool HaySugeridos => Sugeridos.Count > 0;
    public bool HayAbonosTurno => AbonosTurno.Count > 0;
    public bool SinAbonosTurno => AbonosTurno.Count == 0;

    public string TextoTotalTurno =>
        $"{AbonosTurno.Count} abono(s) · ${AbonosTurno.Where(a => a.Estado != "RECHAZADO").Sum(a => a.Monto):N2}";

    public bool MostrarSugeridos => Resultados.Count == 0 && HaySugeridos && string.IsNullOrWhiteSpace(TextoBusqueda);

    /// <summary>Sin búsqueda y sin sugeridos: ilustración de bienvenida.</summary>
    public bool MostrarBienvenida => Resultados.Count == 0 && !HaySugeridos && string.IsNullOrWhiteSpace(TextoBusqueda);

    public Action? EnfocarMonto { get; set; }
    public Action? EnfocarBusqueda { get; set; }

    /// <summary>«¿Estás seguro?»: cliente, forma, monto, saldo anterior, nuevo, notas y aviso → true = confirmar.</summary>
    public Func<string, string, decimal, decimal, decimal, string, string?, Task<bool>>? SolicitarConfirmacion { get; set; }

    /// <summary>La vista imprime los 2 tantos.</summary>
    public Func<AbonoRegistrado, Task<bool>>? Imprimir { get; set; }

    /// <summary>Tarjeta: revisar tipo, autorización y cliente (importe, esDébito, referencia, cliente).</summary>
    public Func<decimal, bool, string, string, Task<bool>>? SolicitarRevisionTarjeta { get; set; }

    /// <summary>Cliente sin crédito activo: abre Abono a monedero con este cliente (id, nombre).</summary>
    public Func<int, string, Task>? IrAMonedero { get; set; }


    // ---------------- Búsqueda ----------------

    [ObservableProperty]
    private string textoBusqueda = string.Empty;

    public ObservableCollection<ClienteConAdeudo> Resultados { get; } = new();

    [ObservableProperty]
    private ClienteConAdeudo? resultadoSeleccionado;

    [ObservableProperty]
    private string textoEstadoBusqueda = "Escribe nombre, nombre comercial, RFC o código del cliente.";


    // ---------------- Estado de cuenta ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayCliente), nameof(SinCliente), nameof(SinDocumentos))]
    private EstadoCuentaCliente? estadoCuenta;

    public ObservableCollection<DocumentoCredito> Documentos { get; } = new();

    [ObservableProperty]
    private DocumentoCredito? documentoSeleccionado;

    public bool HayCliente => EstadoCuenta is not null;
    public bool SinCliente => EstadoCuenta is null;

    public string NombreCliente =>
        EstadoCuenta?.Cliente is { } c
            ? (string.IsNullOrWhiteSpace(c.NombreComercial) || c.NombreComercial == c.Nombre ? c.Nombre : $"{c.NombreComercial} · {c.Nombre}")
            : "Busca al cliente que viene a abonar";

    partial void OnEstadoCuentaChanged(EstadoCuentaCliente? value)
    {
        OnPropertyChanged(nameof(NombreCliente));
        OnPropertyChanged(nameof(DetalleCliente));
        OnPropertyChanged(nameof(SinCreditoActivo));
        OnPropertyChanged(nameof(HayAvisoCredito));
        OnPropertyChanged(nameof(LineaNoActiva));
        OnPropertyChanged(nameof(TextoLineaNoActiva));
        OnPropertyChanged(nameof(PuedeConfirmar));
    }

    public string DetalleCliente =>
        EstadoCuenta?.Cliente is { } c
            ? string.Join(" · ", new[] { c.Codigo, c.Rfc }.Where(t => !string.IsNullOrWhiteSpace(t)))
            : string.Empty;

    public decimal SaldoAbonable => EstadoCuenta?.AbonableTotal ?? Documentos.Where(d => d.Abonable).Sum(d => d.SaldoAbonable);

    public bool HayPendientesValidacion => EstadoCuenta?.PendientesValidacion is { Cantidad: > 0 };

    public string TextoPendientesValidacion =>
        EstadoCuenta?.PendientesValidacion is { Cantidad: > 0 } p
            ? $"Tiene {p.Cantidad} abono(s) por ${p.Total:N2} esperando validación bancaria de Crédito (todavía no bajan el saldo)."
            : string.Empty;

    // ---------------- Saldo a favor ----------------

    public decimal SaldoFavor => EstadoCuenta?.Credito.SaldoFavor ?? 0m;
    public decimal SaldoFavorPendiente => EstadoCuenta?.Credito.SaldoFavorPendiente ?? 0m;

    public bool HaySaldoFavor => SaldoFavor > 0 || SaldoFavorPendiente > 0;

    public string TextoSaldoFavor =>
        $"Saldo a favor: ${SaldoFavor:N2}" +
        (SaldoFavorPendiente > 0 ? $" · ${SaldoFavorPendiente:N2} por validar" : string.Empty);

    public string? AvisoCredito => string.IsNullOrWhiteSpace(EstadoCuenta?.Credito.Aviso) ? null : EstadoCuenta!.Credito.Aviso;
    public bool HayAvisoCredito => AvisoCredito is not null && !SinCreditoActivo;

    /// <summary>
    /// Sin crédito activo no se reciben abonos a crédito: van a Abono a monedero
    /// (31/12/2026). El servidor también lo rechaza (CLIENTE_SIN_CREDITO).
    /// </summary>
    public bool SinCreditoActivo =>
        EstadoCuenta is { } e && (e.Cliente?.PuedeAbonarCredito ?? e.Credito.TieneLinea) == false;

    /// <summary>
    /// Línea suspendida o vencida con deuda: sí abona, pero solo hasta lo que
    /// debe (sin saldo a favor). El servidor lo rechaza con MONTO_EXCEDE_SALDO.
    /// </summary>
    public bool LineaNoActiva =>
        EstadoCuenta is { } e && !SinCreditoActivo && e.Cliente?.TieneCreditoActivo == false;

    public string TextoLineaNoActiva =>
        $"Su crédito no está activo: solo puede abonar a lo que debe (hasta ${SaldoAbonable:N2}). Lo demás va en Abono a monedero.";

    public const string TextoSinCreditoActivo =
        "Este cliente no tiene crédito activo. Regístralo en Abono a monedero.";

    [RelayCommand]
    private async Task IrAMonederoAsync()
    {
        if (EstadoCuenta?.Cliente is { } c && IrAMonedero is not null)
            await IrAMonedero(c.Id, NombreCliente);
    }

    public ObservableCollection<MovimientoSaldoFavor> MovimientosSaldoFavor { get; } = new();
    public bool HayMovimientosSaldoFavor => MovimientosSaldoFavor.Count > 0;

    /// <summary>Cliente sin documentos pendientes: el abono queda todo a favor.</summary>
    public bool SinDocumentos => HayCliente && Documentos.Count == 0;

    /// <summary>Automático: lo que pasa de lo abonable queda como saldo a favor.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayExcedente), nameof(TextoExcedente))]
    private decimal excedenteFavor;

    public bool HayExcedente => ExcedenteFavor > 0;

    public string TextoExcedente =>
        ExcedenteFavor <= 0 ? string.Empty
        : TextoRepartoExcedente(MontoCalculado - ExcedenteFavor, ExcedenteFavor) +
          (QuedaPendiente ? " cuando Crédito valide el depósito." : ".");

    private static string TextoRepartoExcedente(decimal aDeuda, decimal aFavor) =>
        aDeuda > 0
            ? $"Se aplican ${aDeuda:N2} a la deuda y ${aFavor:N2} quedan como saldo a favor"
            : $"El cliente no tiene deuda abonable: los ${aFavor:N2} quedan como saldo a favor";

    public bool HayBloqueo => EstadoCuenta?.Credito.MotivosBloqueo.Count > 0;

    public string TextoBloqueo => string.Join(" · ", EstadoCuenta?.Credito.MotivosBloqueo ?? new());


    // ---------------- Captura ----------------

    [ObservableProperty]
    private string textoMonto = string.Empty;

    /// <summary>false = FIFO automático; true = notas marcadas.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsFifo), nameof(TextoModo))]
    private bool modoManual;

    public bool EsFifo => !ModoManual;

    public string TextoModo => ModoManual ? "Notas marcadas (Espacio)" : "Automático: la más antigua primero";

    public IReadOnlyList<FormaPagoAbono> FormasPago => FormaPagoAbono.Todas;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PideReferencia), nameof(QuedaPendiente), nameof(TextoExcedente))]
    private FormaPagoAbono formaPago = FormaPagoAbono.Todas[0];

    public bool PideReferencia => FormaPago.RequiereReferencia;
    public bool QuedaPendiente => FormaPago.QuedaPendiente;

    [ObservableProperty]
    private string referencia = string.Empty;

    [ObservableProperty]
    private string observaciones = string.Empty;

    [ObservableProperty]
    private string correo = string.Empty;

    [ObservableProperty]
    private decimal montoCalculado;

    public string TextoSaldoAnterior => $"${(EstadoCuenta?.Credito.SaldoDeudor ?? 0m):N2}";
    public string TextoAbono => $"${MontoCalculado:N2}";
    public string TextoNuevoSaldo => $"${Math.Max(0m, (EstadoCuenta?.Credito.SaldoDeudor ?? 0m) - (MontoCalculado - ExcedenteFavor)):N2}";


    // ---------------- Estado ----------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeConfirmar))]
    private bool estaCargando;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayResultado), nameof(PuedeConfirmar))]
    private AbonoRegistrado? resultado;

    [ObservableProperty]
    private string textoResultado = string.Empty;

    [ObservableProperty]
    private string textoRep = string.Empty;

    public bool HayResultado => Resultado is not null;

    /// <summary>Notas marcadas: el monto pasa lo abonable de esas notas (en automático, lo que pase va a saldo a favor).</summary>
    private bool _excedeSaldo;

    public bool PuedeConfirmar => HayCliente && !SinCreditoActivo && !EstaCargando && Resultado is null && MontoCalculado > 0 && !_excedeSaldo;


    // =========================================================
    // AL ENTRAR A LA PANTALLA
    // =========================================================

    public async Task IniciarAsync()
    {
        if (Resultado is null && EstadoCuenta is null)
            TextoBusqueda = string.Empty;

        Resultados.CollectionChanged -= ResultadosCambiaron;
        Resultados.CollectionChanged += ResultadosCambiaron;

        await Task.WhenAll(CargarSugeridosAsync(), CargarAbonosTurnoAsync());

        if (EstadoCuenta is null)
            EnfocarBusqueda?.Invoke();
    }


    private void ResultadosCambiaron(object? sender, System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(MostrarSugeridos));
        OnPropertyChanged(nameof(MostrarBienvenida));
    }


    /// <summary>Clientes con más adeudo vencido (sin escribir nada).</summary>
    private async Task CargarSugeridosAsync()
    {
        var r = await _servicio.BuscarClientesAsync(string.Empty);
        Sugeridos.Clear();
        if (r.Ok)
            foreach (var c in r.Data ?? new())
                Sugeridos.Add(c);

        OnPropertyChanged(nameof(HaySugeridos));
        OnPropertyChanged(nameof(MostrarSugeridos));
        OnPropertyChanged(nameof(MostrarBienvenida));
    }


    [RelayCommand]
    public async Task CargarAbonosTurnoAsync()
    {
        if (!PosSession.TieneTurnoActivo)
            return;

        var r = await _servicio.DelTurnoAsync(PosSession.IdTurno);
        AbonosTurno.Clear();
        if (r.Ok)
            foreach (var a in r.Data ?? new())
                AbonosTurno.Add(a);

        OnPropertyChanged(nameof(HayAbonosTurno));
        OnPropertyChanged(nameof(SinAbonosTurno));
        OnPropertyChanged(nameof(TextoTotalTurno));
    }


    [RelayCommand]
    private async Task ReimprimirDelTurnoAsync(AbonoRegistrado? abono)
    {
        if (abono is null || Imprimir is null)
            return;

        abono.Caja ??= PosSession.CodigoCaja;
        await Imprimir(abono);
    }


    // =========================================================
    // BÚSQUEDA
    // =========================================================

    partial void OnTextoBusquedaChanged(string value)
    {
        OnPropertyChanged(nameof(MostrarSugeridos));
        OnPropertyChanged(nameof(MostrarBienvenida));

        _busqueda?.Cancel();
        _busqueda = new CancellationTokenSource();
        var token = _busqueda.Token;
        var texto = value.Trim();

        if (texto.Length < 2)
        {
            Resultados.Clear();
            TextoEstadoBusqueda = "Escribe nombre, nombre comercial, RFC o código del cliente.";
            return;
        }

        _ = BuscarAsync(texto, token);
    }


    private async Task BuscarAsync(string texto, CancellationToken token)
    {
        try
        {
            await Task.Delay(280, token);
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
                ? "Sin clientes para esa búsqueda."
                : "↑ ↓ para elegir · Enter para abrir su estado de cuenta";
        }
        catch (TaskCanceledException)
        {
        }
    }


    /// <summary>Abre un cliente por id (al venir de Abono a monedero).</summary>
    public Task AbrirClientePorIdAsync(int idCliente, string nombre) =>
        AbrirClienteAsync(new ClienteConAdeudo { Id = idCliente, Nombre = nombre });


    [RelayCommand]
    public async Task AbrirClienteAsync(ClienteConAdeudo? cliente)
    {
        cliente ??= ResultadoSeleccionado;
        if (cliente is null)
            return;

        MensajeError = string.Empty;
        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.EstadoCuentaAsync(cliente.Id);

            if (!respuesta.Ok || respuesta.Data is null)
            {
                MensajeError = respuesta.Msg ?? "No fue posible consultar el estado de cuenta.";
                return;
            }

            CargarEstado(respuesta.Data);
            EnfocarMonto?.Invoke();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    private void CargarEstado(EstadoCuentaCliente estado)
    {
        RequiereFactura = false;

        foreach (var d in Documentos)
            d.PropertyChanged -= Documento_PropertyChanged;

        Documentos.Clear();

        foreach (var d in estado.Documentos)
        {
            d.PropertyChanged += Documento_PropertyChanged;
            Documentos.Add(d);
        }

        MovimientosSaldoFavor.Clear();
        foreach (var m in estado.MovimientosSaldoFavor)
            MovimientosSaldoFavor.Add(m);

        EstadoCuenta = estado;
        Correo = estado.Cliente?.Correo ?? string.Empty;
        TextoMonto = string.Empty;
        ModoManual = false;
        Resultado = null;
        NuevoUuid();
        DocumentoSeleccionado = Documentos.FirstOrDefault(d => d.Abonable);

        OnPropertyChanged(nameof(NombreCliente));
        OnPropertyChanged(nameof(DetalleCliente));
        OnPropertyChanged(nameof(HayPendientesValidacion));
        OnPropertyChanged(nameof(TextoPendientesValidacion));
        OnPropertyChanged(nameof(HayBloqueo));
        OnPropertyChanged(nameof(TextoBloqueo));
        OnPropertyChanged(nameof(SaldoAbonable));
        OnPropertyChanged(nameof(SaldoFavor));
        OnPropertyChanged(nameof(SaldoFavorPendiente));
        OnPropertyChanged(nameof(HaySaldoFavor));
        OnPropertyChanged(nameof(TextoSaldoFavor));
        OnPropertyChanged(nameof(AvisoCredito));
        OnPropertyChanged(nameof(HayAvisoCredito));
        OnPropertyChanged(nameof(SinCreditoActivo));
        OnPropertyChanged(nameof(LineaNoActiva));
        OnPropertyChanged(nameof(TextoLineaNoActiva));
        OnPropertyChanged(nameof(PuedeConfirmar));
        OnPropertyChanged(nameof(HayMovimientosSaldoFavor));
        OnPropertyChanged(nameof(SinDocumentos));
        Recalcular();
        ReponerPendiente();
    }


    /// <summary>Si este cliente tiene un abono sin confirmar, se avisa y (en automático) se repone monto y forma.</summary>
    private void ReponerPendiente()
    {
        var p = _pendiente;
        if (p is null || Resultado is not null)
            return;

        if (!PosSession.TieneTurnoActivo || p.IdTurno != PosSession.IdTurno)
        {
            _pendiente = null;
            return;
        }

        if (p.IdCliente != (EstadoCuenta?.Cliente?.Id ?? 0))
            return;

        if (!p.Manual)
        {
            FormaPago = p.Forma;
            TextoMonto = p.Monto.ToString("0.00", CultureInfo.InvariantCulture);
        }

        MensajeError = $"El abono de ${p.Monto:N2} en {p.Forma.Nombre} no se confirmó (el servidor no respondió). " +
                       "Revisa «Abonos del turno»; si confirmas otra vez con el mismo monto y forma de pago, no se cobra dos veces.";
    }


    [RelayCommand]
    private void CambiarCliente()
    {
        EstadoCuenta = null;
        Documentos.Clear();
        Resultado = null;
        MensajeError = string.Empty;
        TextoMonto = string.Empty;
        EnfocarBusqueda?.Invoke();
    }


    // =========================================================
    // REPARTO (vista previa)
    // =========================================================

    /// <summary>El monto lo puso el sistema (suma de notas marcadas), no el cajero.</summary>
    private bool _montoAutomatico;

    partial void OnTextoMontoChanged(string value)
    {
        if (!_recalculando)
            _montoAutomatico = false;

        Recalcular();
    }
    partial void OnModoManualChanged(bool value) => Recalcular();
    partial void OnFormaPagoChanged(FormaPagoAbono value) => NuevoUuid();

    private bool _recalculando;

    private void Documento_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DocumentoCredito.Seleccionado))
        {
            // Marcar una nota pasa a modo manual.
            if (!ModoManual && Documentos.Any(d => d.Seleccionado))
                ModoManual = true;
            else
                Recalcular();
        }
    }


    /// <summary>Espacio sobre la nota resaltada: marcar/desmarcar.</summary>
    [RelayCommand]
    public void AlternarDocumento(DocumentoCredito? documento)
    {
        documento ??= DocumentoSeleccionado;
        if (documento is null || !documento.Abonable || Resultado is not null)
            return;

        documento.Seleccionado = !documento.Seleccionado;
    }


    [RelayCommand]
    private void UsarFifo()
    {
        if (_montoAutomatico)
        {
            _montoAutomatico = false;
            TextoMonto = string.Empty;
        }

        foreach (var d in Documentos)
            d.Seleccionado = false;
        ModoManual = false;
    }


    /// <summary>Monto = todo lo abonable (FIFO) o todo lo marcado (manual).</summary>
    [RelayCommand]
    private void LiquidarTodo()
    {
        var total = ModoManual
            ? Documentos.Where(d => d.Seleccionado && d.Abonable).Sum(d => d.SaldoAbonable)
            : SaldoAbonable;
        TextoMonto = total.ToString("0.00", CultureInfo.InvariantCulture);
    }


    private void Recalcular()
    {
        if (_recalculando)
            return;

        _recalculando = true;

        try
        {
            var candidatos = Documentos
                .Where(d => d.Abonable && d.SaldoAbonable > 0 && (!ModoManual || d.Seleccionado))
                .ToList();

            var monto = LeerMonto(TextoMonto);

            // Notas marcadas: el monto se llena solo con la suma de lo marcado
            // (y se puede corregir a mano; si lo corrigen, ya no se toca).
            if (ModoManual && (monto is null || _montoAutomatico))
            {
                monto = candidatos.Sum(d => d.SaldoAbonable);
                TextoMonto = monto > 0 ? monto.Value.ToString("N2", CultureInfo.InvariantCulture) : string.Empty;
                _montoAutomatico = true;
                if (monto == 0) monto = null;
            }

            var restante = monto ?? 0m;

            foreach (var d in Documentos)
            {
                if (!candidatos.Contains(d) || restante <= 0)
                {
                    d.MontoAplicar = 0m;
                    continue;
                }

                var aplicar = Math.Min(restante, d.SaldoAbonable);
                d.MontoAplicar = aplicar;
                restante -= aplicar;
            }

            MontoCalculado = monto ?? 0m;

            // Notas marcadas: no se puede pasar de lo que deben esas notas.
            // Automático (FIFO): lo que pase de lo abonable queda a favor.
            var abonable = ModoManual ? candidatos.Sum(d => d.SaldoAbonable) : SaldoAbonableFifo(candidatos);
            // Línea no activa: tampoco en automático se deja saldo a favor.
            _excedeSaldo = (ModoManual || LineaNoActiva) && monto > abonable;
            ExcedenteFavor = !ModoManual && !LineaNoActiva && monto > abonable ? monto.Value - abonable : 0m;
            MensajeError = !_excedeSaldo ? string.Empty
                : LineaNoActiva
                    ? $"Su crédito no está activo: el abono no puede pasar de lo que debe (${abonable:N2}). El resto, regístralo en Abono a monedero."
                    : candidatos.Count > 0
                        ? $"El abono no puede ser mayor que lo abonable de las notas marcadas (${abonable:N2}). Para dejar el resto a favor, usa el modo automático."
                        : string.Empty;

            NuevoUuid();
            OnPropertyChanged(nameof(TextoExcedente));
            OnPropertyChanged(nameof(TextoAbono));
            OnPropertyChanged(nameof(TextoNuevoSaldo));
            OnPropertyChanged(nameof(TextoSaldoAnterior));
            OnPropertyChanged(nameof(PuedeConfirmar));
        }
        finally
        {
            _recalculando = false;
        }
    }


    /// <summary>Lo máximo que se aplica hoy a documentos en automático (abonable_total del servidor).</summary>
    private decimal SaldoAbonableFifo(List<DocumentoCredito> candidatos) =>
        EstadoCuenta?.AbonableTotal ?? candidatos.Sum(d => d.SaldoAbonable);


    /// <summary>«1,500.50», «1500.5» o «$1,500».</summary>
    private static decimal? LeerMonto(string texto)
    {
        var limpio = (texto ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) && valor > 0
            ? Math.Round(valor, 2)
            : null;
    }


    private void NuevoUuid()
    {
        if (Resultado is not null)
            return;

        // Mismo cliente, monto y forma que el abono sin confirmar: mismo uuid.
        var p = _pendiente;
        _uuidOperacion =
            p is not null &&
            p.IdTurno == PosSession.IdTurno &&
            p.IdCliente == (EstadoCuenta?.Cliente?.Id ?? 0) &&
            p.Monto == MontoCalculado &&
            p.Forma == FormaPago
                ? p.Uuid
                : Guid.NewGuid().ToString();
    }


    // =========================================================
    // CONFIRMAR
    // =========================================================

    [RelayCommand]
    public async Task ConfirmarAsync()
    {
        if (!PuedeConfirmar || EstadoCuenta?.Cliente is null)
            return;

        MensajeError = string.Empty;

        if (SinCreditoActivo)
        {
            MensajeError = TextoSinCreditoActivo;
            return;
        }

        var candidatos = Documentos.Where(d => d.MontoAplicar > 0).ToList();

        // Automático sin documentos (cliente sin deuda) es válido: todo
        // queda a favor. Notas marcadas sí necesita al menos una.
        if (ModoManual && candidatos.Count == 0)
        {
            MensajeError = "Marca al menos una nota con Espacio.";
            return;
        }

        if (MontoCalculado <= 0)
        {
            MensajeError = "Escribe el monto a abonar.";
            return;
        }

        if (ModoManual &&
            MontoCalculado > Documentos.Where(d => d.Abonable && d.Seleccionado).Sum(d => d.SaldoAbonable) + 0.005m)
        {
            MensajeError = "El abono es mayor que el saldo de las notas marcadas.";
            return;
        }

        var aFavor = ModoManual ? 0m : ExcedenteFavor;

        if (PideReferencia && string.IsNullOrWhiteSpace(Referencia))
        {
            MensajeError = $"Escribe la referencia o folio bancario ({FormaPago.Nombre}).";
            return;
        }

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para recibir abonos.";
            return;
        }

        // Tarjeta: primero se revisan los datos del voucher.
        if (FormaPago.Clave is "04" or "28" && SolicitarRevisionTarjeta is not null &&
            !await SolicitarRevisionTarjeta(MontoCalculado, FormaPago.Clave == "28", Referencia?.Trim() ?? string.Empty, NombreCliente))
            return;

        // ¿Estás seguro? (con el resumen de lo que se va a aplicar)
        if (SolicitarConfirmacion is not null)
        {
            var notas = string.Join(Environment.NewLine, candidatos.Select(d =>
                $"• {d.Folio}: ${d.MontoAplicar:N2}" + (d.SeLiquida ? " (liquida)" : $" (queda ${d.SaldoAbonable - d.MontoAplicar:N2})")));
            if (aFavor > 0)
                notas += (notas.Length > 0 ? Environment.NewLine : string.Empty) + $"• Saldo a favor: ${aFavor:N2}";
            var anterior = EstadoCuenta.Credito.SaldoDeudor;
            var avisos = new List<string>();
            if (aFavor > 0)
                avisos.Add(TextoRepartoExcedente(MontoCalculado - aFavor, aFavor) + ".");
            if (FormaPago.QuedaPendiente)
                avisos.Add(aFavor > 0
                    ? "Transferencia, cheque o depósito: se entrega recibo PROVISIONAL; la deuda no baja ni se acredita el saldo a favor hasta que Crédito valide el depósito."
                    : "Transferencia, cheque o depósito: se entrega recibo PROVISIONAL y el saldo baja cuando Crédito valide el depósito.");
            var aviso = avisos.Count > 0 ? string.Join(Environment.NewLine, avisos) : null;

            var seguro = await SolicitarConfirmacion(
                NombreCliente,
                FormaPago.Texto + (string.IsNullOrWhiteSpace(Referencia) ? string.Empty : $" · Ref. {Referencia.Trim()}"),
                MontoCalculado,
                anterior,
                Math.Max(0m, anterior - (FormaPago.QuedaPendiente ? 0m : MontoCalculado - aFavor)),
                notas,
                aviso);

            if (!seguro)
                return;
        }

        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.RegistrarAsync(new RegistrarAbonoRequest
            {
                UuidOperacion = _uuidOperacion,
                IdCliente = EstadoCuenta.Cliente.Id,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                Monto = MontoCalculado,
                Modo = ModoManual ? "DOCUMENTOS" : "FIFO",
                Aplicaciones = ModoManual
                    ? candidatos.Select(d => new AplicacionAbono { IdDocumentoCredito = d.Id, Monto = d.MontoAplicar }).ToList()
                    : null,
                FormaPagoSat = FormaPago.Clave,
                TipoTransferencia = FormaPago.TipoTransferencia,
                Referencia = string.IsNullOrWhiteSpace(Referencia) ? null : Referencia.Trim(),
                Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim(),
                Correo = string.IsNullOrWhiteSpace(Correo) ? null : Correo.Trim(),
                RequiereFactura = RequiereFactura
            });

            if (!respuesta.Ok || respuesta.Data is null)
            {
                // Sin respuesta: el servidor pudo aplicarlo; se guarda para reusar
                // el uuid. Rechazo del servidor: no quedó, se olvida.
                _pendiente = respuesta.Codigo == AbonosService.SinRespuesta
                    ? new AbonoPendiente(_uuidOperacion, PosSession.IdTurno, EstadoCuenta.Cliente.Id, MontoCalculado, FormaPago, ModoManual)
                    : null;

                MensajeError = respuesta.Msg ?? "No fue posible registrar el abono.";
                return;
            }

            _pendiente = null;

            var abono = respuesta.Data;
            abono.Caja ??= PosSession.CodigoCaja;
            abono.Cajero ??= PosSession.NombreUsuario;
            // De la forma de pago dependen cuántos tantos se imprimen.
            if (string.IsNullOrWhiteSpace(abono.FormaPagoSat))
                abono.FormaPagoSat = FormaPago.Clave;
            if (FormaPago.EsDeposito && abono.FormaPagoSat == "03")
            {
                abono.TipoTransferencia ??= FormaPago.TipoTransferencia;
                abono.FormaPagoTexto = "Depósito bancario";
            }
            abono.Cliente ??= new ClienteRecibo { Nombre = EstadoCuenta.Cliente.Nombre, Rfc = EstadoCuenta.Cliente.Rfc };
            abono.RequiereFactura |= RequiereFactura;
            Resultado = abono;

            TextoResultado = abono.EsPendienteValidacion
                ? $"Abono {abono.TextoFolio} por ${abono.Monto:N2} RECIBIDO: queda pendiente de validación bancaria. " +
                  (abono.GeneraSaldoFavor
                      ? $"Cuando Crédito confirme el depósito se aplican ${abono.AplicadoDeuda:N2} a la deuda y ${abono.MontoSaldoFavor:N2} quedan a favor (todavía no se acreditan)."
                      : "El saldo baja cuando Crédito confirme el depósito.")
                : $"Abono {abono.TextoFolio} por ${abono.Monto:N2} aplicado. Nuevo saldo ${abono.SaldoNuevo:N2}" +
                  (abono.GeneraSaldoFavor
                      ? $" · ${abono.MontoSaldoFavor:N2} a saldo a favor (total a favor ${abono.SaldoFavorNuevo ?? abono.MontoSaldoFavor:N2})"
                      : string.Empty) +
                  (abono.CreditoLiberado ? " · crédito liberado ✓" : string.Empty);

            if (abono.Idempotente)
                TextoResultado = "Este abono ya estaba registrado (no se cobró dos veces). " + TextoResultado;

            if (!string.IsNullOrWhiteSpace(abono.Mensaje) && abono.EsPendienteValidacion)
                TextoResultado += " " + abono.Mensaje!.Trim();

            if (abono.RequiereFactura)
                TextoResultado += " " + AbonoMensajes.EntregaFactura;

            TextoRep = abono.Rep switch
            {
                null => string.Empty,
                { Timbrado: true } r => $"Complemento de pago {r.SerieFolio} timbrado (UUID {r.Uuid}).",
                { NoAplica: true } => string.Empty,
                // Cheque/transferencia, varias cuentas bancarias o respuesta dudosa del SAT: lo emite Facturación (no es error de la caja).
                { EnRevision: true } r => $"Complemento de pago pendiente de Facturación: lo timbra desde REP. {r.Mensaje}".TrimEnd(),
                var r => $"Complemento de pago pendiente: {r.Mensaje} Se reintenta solo; Facturación lo da seguimiento."
            };

            if (Imprimir is not null && !await Imprimir(abono))
                TextoResultado += " No se pudo imprimir: usa «Reimprimir».";

            // Los recuadros y las notas muestran ya los saldos nuevos.
            await RefrescarEstadoAsync(EstadoCuenta.Cliente.Id);
            await CargarAbonosTurnoAsync();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    /// <summary>Vuelve a leer el estado de cuenta sin quitar el resultado del abono.</summary>
    private async Task RefrescarEstadoAsync(int idCliente)
    {
        var respuesta = await _servicio.EstadoCuentaAsync(idCliente);
        if (!respuesta.Ok || respuesta.Data is null)
            return;

        var resultado = Resultado;
        var textoResultado = TextoResultado;
        var textoRep = TextoRep;

        CargarEstado(respuesta.Data);

        Resultado = resultado;
        TextoResultado = textoResultado;
        TextoRep = textoRep;
    }


    [RelayCommand]
    private async Task ReimprimirAsync()
    {
        if (Resultado is not null && Imprimir is not null)
            await Imprimir(Resultado);
    }


    /// <summary>Otro abono del mismo cliente: recarga su estado de cuenta.</summary>
    [RelayCommand]
    private async Task NuevoAbonoAsync()
    {
        var id = EstadoCuenta?.Cliente?.Id ?? 0;
        Resultado = null;
        TextoRep = string.Empty;
        TextoResultado = string.Empty;
        Referencia = string.Empty;
        Observaciones = string.Empty;
        RequiereFactura = false;

        if (id > 0)
            await AbrirClienteAsync(new ClienteConAdeudo { Id = id });
    }
}
