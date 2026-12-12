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

    public Action? EnfocarMonto { get; set; }
    public Action? EnfocarBusqueda { get; set; }

    /// <summary>La vista imprime los 2 tantos.</summary>
    public Func<AbonoRegistrado, Task<bool>>? Imprimir { get; set; }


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
    [NotifyPropertyChangedFor(nameof(HayCliente), nameof(SinCliente))]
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
    [NotifyPropertyChangedFor(nameof(PideReferencia), nameof(QuedaPendiente))]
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
    public string TextoNuevoSaldo => $"${Math.Max(0m, (EstadoCuenta?.Credito.SaldoDeudor ?? 0m) - MontoCalculado):N2}";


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

    /// <summary>El monto escrito pasa lo que se puede abonar.</summary>
    private bool _excedeSaldo;

    public bool PuedeConfirmar => HayCliente && !EstaCargando && Resultado is null && MontoCalculado > 0 && !_excedeSaldo;


    // =========================================================
    // BÚSQUEDA
    // =========================================================

    partial void OnTextoBusquedaChanged(string value)
    {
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
                ? "Sin clientes con adeudo para esa búsqueda."
                : "↑ ↓ para elegir · Enter para abrir su estado de cuenta";
        }
        catch (TaskCanceledException)
        {
        }
    }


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
        foreach (var d in Documentos)
            d.PropertyChanged -= Documento_PropertyChanged;

        Documentos.Clear();

        foreach (var d in estado.Documentos)
        {
            d.PropertyChanged += Documento_PropertyChanged;
            Documentos.Add(d);
        }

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
        Recalcular();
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

    partial void OnTextoMontoChanged(string value) => Recalcular();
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

            // Manual sin monto escrito: se paga lo marcado completo.
            if (ModoManual && monto is null)
                monto = candidatos.Sum(d => d.SaldoAbonable);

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
            _excedeSaldo = monto > candidatos.Sum(d => d.SaldoAbonable);
            MensajeError = _excedeSaldo && candidatos.Count > 0
                ? $"El abono no puede ser mayor que lo abonable{(ModoManual ? " de las notas marcadas" : "")} (${candidatos.Sum(d => d.SaldoAbonable):N2})."
                : string.Empty;

            NuevoUuid();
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
        if (Resultado is null)
            _uuidOperacion = Guid.NewGuid().ToString();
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

        var candidatos = Documentos.Where(d => d.MontoAplicar > 0).ToList();

        if (candidatos.Count == 0)
        {
            MensajeError = ModoManual ? "Marca al menos una nota con Espacio." : "Escribe el monto a abonar.";
            return;
        }

        if (MontoCalculado > Documentos.Where(d => d.Abonable && (!ModoManual || d.Seleccionado)).Sum(d => d.SaldoAbonable) + 0.005m)
        {
            MensajeError = "El abono es mayor que el saldo.";
            return;
        }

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
                Referencia = string.IsNullOrWhiteSpace(Referencia) ? null : Referencia.Trim(),
                Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim(),
                Correo = string.IsNullOrWhiteSpace(Correo) ? null : Correo.Trim()
            });

            if (!respuesta.Ok || respuesta.Data is null)
            {
                MensajeError = respuesta.Msg ?? "No fue posible registrar el abono.";
                return;
            }

            var abono = respuesta.Data;
            abono.Caja ??= PosSession.CodigoCaja;
            abono.Cajero ??= PosSession.NombreUsuario;
            abono.Cliente ??= new ClienteRecibo { Nombre = EstadoCuenta.Cliente.Nombre, Rfc = EstadoCuenta.Cliente.Rfc };
            Resultado = abono;

            TextoResultado = abono.EsPendienteValidacion
                ? $"Abono {abono.TextoFolio} por ${abono.Monto:N2} RECIBIDO: queda pendiente de validación bancaria. El saldo baja cuando Crédito confirme el depósito."
                : $"Abono {abono.TextoFolio} por ${abono.Monto:N2} aplicado. Nuevo saldo ${abono.SaldoNuevo:N2}" +
                  (abono.CreditoLiberado ? " · crédito liberado ✓" : string.Empty);

            TextoRep = abono.Rep switch
            {
                null => string.Empty,
                { Timbrado: true } r => $"Complemento de pago {r.SerieFolio} timbrado (UUID {r.Uuid}).",
                { NoAplica: true } => string.Empty,
                { RequiereRevision: true } r => $"Complemento de pago: respuesta dudosa del SAT, lo revisa Facturación. {r.Mensaje}",
                var r => $"Complemento de pago pendiente: {r.Mensaje} Se reintenta solo; Facturación lo da seguimiento."
            };

            if (Imprimir is not null && !await Imprimir(abono))
                TextoResultado += " No se pudo imprimir: usa «Reimprimir».";

            // Los recuadros y las notas muestran ya los saldos nuevos.
            await RefrescarEstadoAsync(EstadoCuenta.Cliente.Id);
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

        if (id > 0)
            await AbrirClienteAsync(new ClienteConAdeudo { Id = id });
    }
}
