using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Documentos;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Documentos;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Transferencias;
using NovaCoreESDM.ViewModels.Saldos;

namespace NovaCoreESDM.ViewModels.Documentos;

/// <summary>
/// Cotizaciones / Remisiones que se pagan en caja: buscar el documento →
/// capturar los pagos (mixto, siempre el total) o mandarlo a crédito →
/// cobrar e imprimir. Los cobros del turno se reimprimen o se cancelan
/// (solo con el turno abierto y con supervisor).
/// </summary>
public partial class DocumentosCobroViewModel : ViewModelBase
{
    private readonly DocumentosCobroService _servicio = new();
    private CancellationTokenSource? _busqueda;

    /// <summary>Mismo uuid mientras no cambie el cobro: un reintento no lo duplica.</summary>
    private string _uuidCobro = Guid.NewGuid().ToString();

    public ObservableCollection<DocumentoPorCobrar> Documentos { get; } = new();
    public ObservableCollection<PagoCapturado> Pagos { get; } = new();
    public ObservableCollection<CobroDocumento> CobrosTurno { get; } = new();
    public ObservableCollection<CuentaTransferencia> Cuentas { get; } = new();

    public Action? EnfocarBusqueda { get; set; }
    public Action? EnfocarMonto { get; set; }

    /// <summary>«¿Estás seguro?»: título, renglones y aviso → true = confirmar.</summary>
    public Func<string, string, string?, Task<bool>>? SolicitarConfirmacion { get; set; }

    /// <summary>Tarjeta: revisar tipo, autorización y cliente (importe, esDébito, referencia, cliente).</summary>
    public Func<decimal, bool, string, string, Task<bool>>? SolicitarRevisionTarjeta { get; set; }

    /// <summary>Cancelación: cobro → (motivo, usuario, contraseña) del supervisor, o null si no se cancela.</summary>
    public Func<CobroDocumento, Task<(string Motivo, string Usuario, string Password)?>>? SolicitarCancelacion { get; set; }

    public Func<CobroDocumento, Task<bool>>? Imprimir { get; set; }


    // =========================================================
    // BÚSQUEDA
    // =========================================================

    [ObservableProperty]
    private string textoBusqueda = string.Empty;

    [ObservableProperty]
    private DocumentoPorCobrar? documentoSeleccionado;

    [ObservableProperty]
    private string textoEstadoBusqueda = "Cargando documentos por cobrar…";

    public bool HayDocumentos => Documentos.Count > 0;
    public bool SinDocumentos => Documentos.Count == 0;


    // =========================================================
    // DOCUMENTO ELEGIDO
    // =========================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayDocumento), nameof(SinDocumento), nameof(ACobrar), nameof(TextoACobrar),
        nameof(TextoCredito), nameof(HayAnticipo), nameof(AnticipoCubreTotal), nameof(TextoAnticipo), nameof(HayPartidas))]
    private DocumentoPorCobrar? documento;

    public bool HayDocumento => Documento is not null;
    public bool SinDocumento => Documento is null;
    public bool HayPartidas => Documento?.Partidas.Count > 0;

    public decimal ACobrar => Documento?.ACobrar ?? 0m;
    public string TextoACobrar => $"${ACobrar:N2}";

    public bool HayAnticipo => Documento?.TieneAnticipo == true;
    /// <summary>El anticipo solo sirve si cubre el total: entonces es el único pago.</summary>
    public bool AnticipoCubreTotal =>
        Documento is { } d && (d.AnticipoCubre ?? (d.AnticipoDisponible >= d.ACobrar && d.ACobrar > 0));

    public string TextoAnticipo =>
        AnticipoCubreTotal
            ? $"Anticipo disponible del cliente: ${Documento!.AnticipoDisponible:N2}. Cubre el total: se puede pagar con «Anticipo del cliente»."
            : $"Anticipo disponible del cliente: ${Documento?.AnticipoDisponible ?? 0m:N2}. No cubre el total, así que no se usa aquí.";

    /// <summary>En caja siempre se cobra de contado: el cliente con crédito no usa su línea aquí.</summary>
    public string TextoCredito =>
        "En caja siempre se cobra de contado, también a clientes con crédito (no usa su línea). «A crédito» se resuelve en la plataforma.";


    // =========================================================
    // CAPTURA DE PAGOS (mixto, siempre el total)
    // =========================================================

    /// <summary>El anticipo solo aparece si cubre el total y todavía no hay otros pagos.</summary>
    public IReadOnlyList<FormaPagoDocumento> FormasPago =>
        FormaPagoDocumento.Todas.Where(f => !f.EsAnticipo || (AnticipoCubreTotal && Pagos.Count == 0)).ToList();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PideReferencia), nameof(PideCuenta), nameof(EtiquetaReferencia))]
    private FormaPagoDocumento formaPago = FormaPagoDocumento.Todas[0];

    public bool PideReferencia => FormaPago?.RequiereReferencia == true;
    public bool PideCuenta => FormaPago?.PideCuenta == true;
    public string EtiquetaReferencia => FormaPago?.EtiquetaReferencia ?? string.Empty;

    [ObservableProperty]
    private string textoMonto = string.Empty;

    [ObservableProperty]
    private string referencia = string.Empty;

    [ObservableProperty]
    private CuentaTransferencia? cuenta;

    public decimal Pagado => Pagos.Sum(p => p.Monto);
    public decimal Restante => Math.Max(0m, ACobrar - Pagado);
    public decimal Cambio => Math.Max(0m, Pagado - ACobrar);

    public string TextoPagado => $"${Pagado:N2}";
    public string TextoRestante => $"${Restante:N2}";
    public bool HayPagos => Pagos.Count > 0;
    public bool FaltaPagar => Restante > 0;

    public bool PuedeCobrar =>
        HayDocumento && !EstaCargando && Resultado is null &&
        Pagos.Count > 0 && Restante == 0m;

    public string TextoBotonCobrar =>
        $"Cobrar {TextoACobrar} e imprimir  (F10)";


    // =========================================================
    // ESTADO
    // =========================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCobrar))]
    private bool estaCargando;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayResultado), nameof(PuedeCobrar))]
    private CobroDocumento? resultado;

    public bool HayResultado => Resultado is not null;

    [ObservableProperty]
    private string textoResultado = string.Empty;

    public bool HayCobrosTurno => CobrosTurno.Count > 0;

    public string TextoTotalTurno =>
        $"{CobrosTurno.Count(c => !c.EstaCancelado)} cobro(s) · ${CobrosTurno.Where(c => !c.EstaCancelado).Sum(c => c.Total):N2}";

    public bool SinConexion => !ConexionService.EstaEnLinea;


    public DocumentosCobroViewModel()
    {
        Documentos.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HayDocumentos));
            OnPropertyChanged(nameof(SinDocumentos));
        };
        Pagos.CollectionChanged += (_, _) => NotificarPagos();
        CobrosTurno.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(HayCobrosTurno));
            OnPropertyChanged(nameof(TextoTotalTurno));
        };
    }


    // =========================================================
    // AL ENTRAR
    // =========================================================

    public async Task IniciarAsync()
    {
        OnPropertyChanged(nameof(SinConexion));

        if (Cuentas.Count == 0)
            foreach (var c in await CuentasTransferenciaService.ObtenerAsync())
                Cuentas.Add(c);

        await Task.WhenAll(BuscarAsync(TextoBusqueda), CargarCobrosTurnoAsync());

        if (!HayDocumento)
            EnfocarBusqueda?.Invoke();
    }


    partial void OnTextoBusquedaChanged(string value) => _ = BuscarConPausaAsync(value);


    private async Task BuscarConPausaAsync(string texto)
    {
        _busqueda?.Cancel();
        var cts = _busqueda = new CancellationTokenSource();

        try
        {
            await Task.Delay(300, cts.Token);
            await BuscarAsync(texto, cts.Token);
        }
        catch (TaskCanceledException)
        {
        }
    }


    [RelayCommand]
    private Task Actualizar() => BuscarAsync(TextoBusqueda);


    private async Task BuscarAsync(string texto, CancellationToken token = default)
    {
        OnPropertyChanged(nameof(SinConexion));
        var r = await _servicio.ListarAsync(texto);
        if (token.IsCancellationRequested)
            return;

        Documentos.Clear();

        if (!r.Ok || r.Data is null)
        {
            TextoEstadoBusqueda = r.Msg ?? "No fue posible consultar los documentos.";
            return;
        }

        foreach (var d in r.Data.Documentos)
            Documentos.Add(d);

        DocumentoSeleccionado = Documentos.FirstOrDefault();
        TextoEstadoBusqueda = Documentos.Count == 0
            ? (string.IsNullOrWhiteSpace(texto) ? "No hay cotizaciones ni remisiones por cobrar en caja." : "Sin documentos para esa búsqueda.")
            : r.Data.Total > Documentos.Count
                ? $"{Documentos.Count} de {r.Data.Total} · escribe folio o cliente para afinar · Enter para abrir"
                : "↑ ↓ para elegir · Enter para abrir";
    }


    [RelayCommand]
    public async Task AbrirDocumentoAsync(DocumentoPorCobrar? doc)
    {
        doc ??= DocumentoSeleccionado;
        if (doc is null)
            return;

        MensajeError = string.Empty;
        EstaCargando = true;

        try
        {
            // El detalle trae las partidas y el anticipo/crédito al momento.
            var r = await _servicio.DetalleAsync(doc.Tipo, doc.Id);
            if (!r.Ok || r.Data is null)
            {
                MensajeError = r.Msg ?? "No fue posible consultar el documento.";
                return;
            }

            Documento = r.Data;
            Resultado = null;
            TextoResultado = string.Empty;
            LimpiarCaptura();
            OnPropertyChanged(nameof(FormasPago));
            EnfocarMonto?.Invoke();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private async Task CambiarDocumentoAsync()
    {
        Documento = null;
        Resultado = null;
        TextoResultado = string.Empty;
        MensajeError = string.Empty;
        LimpiarCaptura();
        await BuscarAsync(TextoBusqueda);
        EnfocarBusqueda?.Invoke();
    }


    private void LimpiarCaptura()
    {
        Pagos.Clear();
        FormaPago = FormaPagoDocumento.Todas[0];
        OnFormaPagoChanged(FormaPago);
        NuevoUuid();
    }


    private void NuevoUuid() => _uuidCobro = Guid.NewGuid().ToString();


    private void NotificarPagos()
    {
        OnPropertyChanged(nameof(Pagado));
        OnPropertyChanged(nameof(Restante));
        OnPropertyChanged(nameof(Cambio));
        OnPropertyChanged(nameof(TextoPagado));
        OnPropertyChanged(nameof(TextoRestante));
        OnPropertyChanged(nameof(HayPagos));
        OnPropertyChanged(nameof(FaltaPagar));
        OnPropertyChanged(nameof(PuedeCobrar));
        OnPropertyChanged(nameof(FormasPago));
        NuevoUuid();
    }


    // =========================================================
    // PAGOS
    // =========================================================

    /// <summary>Al elegir la forma se propone lo que falta (el anticipo, hasta lo que tiene).</summary>
    partial void OnFormaPagoChanged(FormaPagoDocumento value)
    {
        // La lista de formas se vuelve a armar (anticipo sí/no) y puede soltar la selección.
        if (value is null)
        {
            FormaPago = FormaPagoDocumento.Todas[0];
            return;
        }

        Referencia = string.Empty;
        Cuenta = value.PideCuenta && Cuentas.Count == 1 ? Cuentas[0] : null;

        var propuesto = value.EsAnticipo ? ACobrar : Restante;
        TextoMonto = propuesto > 0 ? propuesto.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
        EnfocarMonto?.Invoke();
    }


    [RelayCommand]
    private async Task AgregarPagoAsync()
    {
        MensajeError = string.Empty;

        if (Documento is null || FormaPago is null)
            return;

        var monto = SaldosViewModel.LeerMonto(TextoMonto);
        if (monto is null)
        {
            MensajeError = "Escribe el monto de este pago.";
            return;
        }

        if (Restante <= 0)
        {
            MensajeError = "Ya está cubierto el total.";
            return;
        }

        // Solo el efectivo puede pasar del restante (da cambio).
        if (FormaPago.Clave != "01" && monto > Restante)
        {
            MensajeError = $"Con {FormaPago.Nombre.ToLowerInvariant()} no se puede pasar de lo que falta (${Restante:N2}).";
            return;
        }

        // El anticipo solo sirve si cubre el total, y entonces es el único pago.
        if (FormaPago.EsAnticipo)
        {
            if (!AnticipoCubreTotal || Pagos.Count > 0)
            {
                MensajeError = "El anticipo solo se usa si cubre el total del documento, y como único pago.";
                return;
            }
            monto = ACobrar;
        }

        if (PideReferencia && string.IsNullOrWhiteSpace(Referencia))
        {
            MensajeError = $"Escribe la {(FormaPago.EsTarjeta ? "autorización del voucher" : FormaPago.Clave == "02" ? "número de cheque" : "referencia bancaria")}.";
            return;
        }

        if (PideCuenta && Cuentas.Count > 0 && Cuenta is null)
        {
            MensajeError = "Elige la cuenta a la que se pagó.";
            return;
        }

        if (FormaPago.EsTarjeta && SolicitarRevisionTarjeta is not null &&
            !await SolicitarRevisionTarjeta(monto.Value, FormaPago.Clave == "28", Referencia.Trim(), Documento.NombreCliente))
            return;

        Pagos.Add(new PagoCapturado
        {
            Forma = FormaPago,
            Monto = monto.Value,
            Referencia = PideReferencia ? Referencia.Trim() : null,
            Cuenta = PideCuenta ? Cuenta : null
        });

        // Lo que falte se propone en efectivo.
        FormaPago = FormaPagoDocumento.Todas[0];
        OnFormaPagoChanged(FormaPago);
    }


    [RelayCommand]
    private void QuitarPago(PagoCapturado? pago)
    {
        if (pago is null || Resultado is not null)
            return;

        Pagos.Remove(pago);
        TextoMonto = Restante.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }


    // =========================================================
    // COBRAR
    // =========================================================

    [RelayCommand]
    public async Task CobrarAsync()
    {
        if (!PuedeCobrar || Documento is null)
            return;

        MensajeError = string.Empty;

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para cobrar cotizaciones y remisiones.";
            return;
        }

        var doc = Documento;
        var cambio = Cambio;

        if (SolicitarConfirmacion is not null)
        {
            var renglones = new List<string>
            {
                $"{doc.TextoTipo} {doc.Folio}",
                $"Cliente: {doc.NombreCliente}",
                $"Total: {TextoACobrar}"
            };
            renglones.AddRange(Pagos.Select(p => $"• {p.TextoForma}: {p.TextoMonto}" + (string.IsNullOrWhiteSpace(p.TextoDetalle) ? string.Empty : $" ({p.TextoDetalle})")));
            if (cambio > 0)
                renglones.Add($"Cambio: ${cambio:N2}");

            var aviso = doc.EsCotizacion ? "Al cobrar se genera la Nota de Remisión de esta cotización." : null;

            if (!await SolicitarConfirmacion("¿Cobrar el documento?", string.Join(Environment.NewLine, renglones), aviso))
                return;
        }

        EstaCargando = true;

        try
        {
            // El efectivo que pasa del total es cambio: al servidor va solo lo que cubre.
            var pagos = Pagos.Select(p => p.ARequest()).ToList();
            if (cambio > 0 && pagos.LastOrDefault(p => p.FormaPagoSat == "01") is { } efectivo)
                efectivo.Monto -= cambio;

            var request = new CobrarDocumentoRequest
            {
                UuidOperacion = _uuidCobro,
                Tipo = doc.Tipo,
                IdDocumento = doc.Id,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                Modalidad = ModalidadCobro.Pago,
                Pagos = pagos.Where(p => p.Monto > 0).ToList()
            };

            var r = await _servicio.CobrarAsync(request);

            // La autorización de tarjeta ya se usó antes: se cobra solo si la cajera lo confirma.
            if (r.Codigo == "AUTORIZACION_DUPLICADA" && SolicitarConfirmacion is not null)
            {
                EstaCargando = false;
                var seguir = await SolicitarConfirmacion("Autorización repetida",
                    r.Msg ?? "Esa autorización de tarjeta ya se registró en otro cobro.",
                    "Cóbralo solo si revisaste el voucher y es un pago distinto.");
                EstaCargando = true;
                if (!seguir)
                {
                    MensajeError = "No se cobró: revisa la autorización del voucher.";
                    return;
                }

                request.ConfirmarAutorizacionDuplicada = true;
                r = await _servicio.CobrarAsync(request);
            }

            // Ya tiene remisión: se abre la remisión, que es la que se cobra.
            if (r.Codigo == "DOCUMENTO_RELACIONADO" && r.Data is { IdRelacionado: > 0 } rel)
            {
                EstaCargando = false;
                var aviso = r.Msg ?? $"Esa cotización ya tiene la remisión {rel.FolioRelacionado}.";
                await AbrirDocumentoAsync(new DocumentoPorCobrar
                {
                    Tipo = rel.TipoRelacionado ?? TipoDocumentoCobro.Remision,
                    Id = rel.IdRelacionado,
                    Folio = rel.FolioRelacionado ?? string.Empty
                });
                MensajeError = aviso + " Se abrió la remisión: cóbrala aquí.";
                return;
            }

            if (!r.Ok || r.Data is null)
            {
                // Sin respuesta: se conserva el uuid para reintentar sin duplicar.
                MensajeError = r.Msg ?? "No fue posible cobrar el documento.";
                if (r.Codigo is "DOCUMENTO_YA_COBRADO" or "DOCUMENTO_RELACIONADO" or "NO_SE_PAGA_EN_CAJA")
                    await BuscarAsync(TextoBusqueda);
                return;
            }

            var cobro = r.Data;
            cobro.Caja ??= new CajaCobro { Id = PosSession.IdCaja, Codigo = PosSession.CodigoCaja };
            cobro.Cajero ??= PosSession.NombreUsuario;
            cobro.Cliente ??= doc.Cliente;
            if (cobro.Total <= 0)
                cobro.Total = doc.ACobrar;
            if (!cobro.EsCredito && cobro.Pagos.Count == 0)
                cobro.Pagos = Pagos.Select(p => p.AComprobante()).ToList();
            if (cobro.Remision is null && !doc.EsCotizacion)
                cobro.Remision = new DocumentoRelacionado { Tipo = doc.Tipo, Id = doc.Id, Folio = doc.Folio };
            if (cobro.Cotizacion is null && doc.EsCotizacion)
                cobro.Cotizacion = new DocumentoRelacionado { Tipo = doc.Tipo, Id = doc.Id, Folio = doc.Folio };

            Resultado = cobro;

            TextoResultado = (cobro.Idempotente ? "Este cobro ya estaba registrado (no se cobró dos veces). " : string.Empty) +
                (cobro.EsCredito
                    ? $"{doc.TextoTipo} {doc.Folio} quedó A CRÉDITO"
                    : $"{doc.TextoTipo} {doc.Folio} cobrada por {cobro.TextoMonto}") +
                (cobro.Remision?.Folio is { } rem && doc.EsCotizacion ? $" · Remisión {rem}" : string.Empty) +
                (cambio > 0 ? $" · Cambio ${cambio:N2}" : string.Empty) + ".";

            if (cobro.AnticipoRestante is > 0 && cobro.Pagos.Any(p => p.FormaPagoSat == FormaPagoDocumento.ClaveAnticipo))
                TextoResultado += $" Le quedan ${cobro.AnticipoRestante:N2} de anticipo.";

            if (Imprimir is not null && !await Imprimir(cobro))
                TextoResultado += " No se pudo imprimir: usa «Reimprimir» en los cobros del turno.";

            await Task.WhenAll(CargarCobrosTurnoAsync(), BuscarAsync(TextoBusqueda));
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private async Task SiguienteAsync() => await CambiarDocumentoAsync();


    // =========================================================
    // COBROS DEL TURNO: reimprimir y cancelar
    // =========================================================

    [RelayCommand]
    public async Task CargarCobrosTurnoAsync()
    {
        if (!PosSession.TieneTurnoActivo)
            return;

        var r = await _servicio.CobrosDelTurnoAsync(PosSession.IdTurno);
        if (!r.Ok)
            return;

        CobrosTurno.Clear();
        foreach (var c in r.Data?.Cobros ?? new())
        {
            c.Caja ??= new CajaCobro { Id = PosSession.IdCaja, Codigo = PosSession.CodigoCaja };
            CobrosTurno.Add(c);
        }
    }


    [RelayCommand]
    private async Task ReimprimirAsync(CobroDocumento? cobro)
    {
        cobro ??= Resultado;
        if (cobro is not null && Imprimir is not null && !await Imprimir(cobro))
            MensajeError = "No se pudo imprimir. Revisa la impresora.";
    }


    [RelayCommand]
    private async Task CancelarCobroAsync(CobroDocumento? cobro)
    {
        if (cobro is null || cobro.EstaCancelado || SolicitarCancelacion is null)
            return;

        MensajeError = string.Empty;

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Solo se cancela con el turno abierto. Después del corte se hace desde la plataforma.";
            return;
        }

        var datos = await SolicitarCancelacion(cobro);
        if (datos is not { } d)
            return;

        EstaCargando = true;

        try
        {
            var r = await _servicio.CancelarAsync(cobro.IdCobro, new CancelarCobroDocumentoRequest
            {
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                Motivo = d.Motivo,
                SupervisorUsuario = d.Usuario,
                SupervisorPassword = d.Password
            });

            if (!r.Ok)
            {
                MensajeError = r.Msg ?? "No fue posible cancelar el cobro.";
                return;
            }

            TextoResultado = $"Cobro {cobro.TextoFolio} ({cobro.TextoDocumento}) cancelado.";
            await Task.WhenAll(CargarCobrosTurnoAsync(), BuscarAsync(TextoBusqueda));
        }
        finally
        {
            EstaCargando = false;
        }
    }
}
