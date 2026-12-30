using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Ventas;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Cobro con tarjeta ligado a la terminal bancaria del catálogo del ERP:
/// la lista de la caja para elegir, la confirmación cuando una autorización
/// se repite en la misma terminal y el detalle de los vouchers en el ticket.
/// </summary>
public partial class VentasViewModel
{
    private readonly List<TicketPagoTarjeta> _pagosTarjetaTicket = new();

    // Venta a la que pertenecen los vouchers de _pagosTarjetaTicket: si cambia
    // (otra venta o venta sin conexión nueva), se empieza la lista de cero para
    // que un ticket nunca imprima vouchers de ventas anteriores.
    private string _ventaPagosTarjetaTicket = string.Empty;

    private string ClaveVentaPagosTarjeta =>
        IdVentaActual > 0 ? $"S{IdVentaActual}" : $"L{UuidVentaActual}";

    /// <summary>
    /// La vista pregunta si la autorización repetida es otro voucher
    /// (true = registrar de todos modos).
    /// </summary>
    public Func<string, Task<bool>>? ConfirmarAutorizacionDuplicadaAsync { get; set; }


    /// <summary>Tarjetas ya cobradas en ESTA venta (para el aviso de la segunda tarjeta).</summary>
    public IReadOnlyList<TicketPagoTarjeta> TarjetasCobradasVenta =>
        _ventaPagosTarjetaTicket == ClaveVentaPagosTarjeta
            ? _pagosTarjetaTicket.ToList()
            : Array.Empty<TicketPagoTarjeta>();

    /// <summary>true = esta venta ya tiene un pago con tarjeta (de cualquier terminal).</summary>
    public bool TienePagoConTarjeta =>
        TarjetasCobradasVenta.Count > 0 ||
        PagosRegistrados.Any(p => p.Metodo.Contains("tarjeta", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Se eligió «2 tarjetas» y ya se cobró la primera: la ventana de cobro
    /// avisa que falta la segunda y deja Tarjeta enfocada.
    /// </summary>
    public bool SegundaTarjetaPendiente { get; set; }


    // =========================================================
    // COBRO CON TARJETA DE RESULTADO DESCONOCIDO
    // =========================================================
    //
    // La terminal (o Mercado Pago) no confirmó si cobró. Antes de cualquier
    // otro cobro de la MISMA venta el cajero debe revisarlo; mientras tanto
    // la venta tampoco cambia de caja a servidor ni al revés.
    //
    // Se guardan en la caja (CobrosInciertosLocal): sobreviven a un reinicio.
    // Cada uno se quita solo cuando se aclara ESE cobro: su terminal contesta
    // que no cobró, queda registrado en la venta, o la venta se termina. Ni
    // «Ya revisé la terminal» ni otro pago cualquiera lo quitan.
    // =========================================================

    private List<CobroIncierto> _cobrosInciertos = new();
    private string _claveCobrosInciertosLeida = string.Empty;

    // El cobro aprobado que se está registrando en este momento.
    private CobroIncierto? _cobroQueSeRegistra;

    /// <summary>Los cobros sin confirmar de ESTA venta (memoria o disco).</summary>
    private List<CobroIncierto> CobrosInciertosDeLaVenta()
    {
        var clave = ClaveVentaPagosTarjeta;

        if (_claveCobrosInciertosLeida != clave)
        {
            _claveCobrosInciertosLeida = clave;
            _cobrosInciertos = HayVentaActiva ? CobrosInciertosLocal.Obtener(clave) : new();
        }

        return _cobrosInciertos;
    }

    private bool HayCobroTarjetaIncierto => CobrosInciertosDeLaVenta().Count > 0;

    /// <summary>Importe de los cobros con tarjeta que quedaron sin confirmar en esta venta (null = ninguno).</summary>
    public decimal? ImporteCobroTarjetaIncierto =>
        CobrosInciertosDeLaVenta() is { Count: > 0 } cobros ? cobros.Sum(c => c.Importe) : null;

    public bool HayCobroMercadoPagoIncierto =>
        CobrosInciertosDeLaVenta().Any(c => c.Terminal == CobroIncierto.MercadoPago);

    /// <summary>
    /// Clave de esta venta en la terminal del banco. Una venta del servidor que
    /// pasó a la caja conserva la suya: así la terminal reconoce sus cobros.
    /// </summary>
    public string ClaveVentaTerminal =>
        _ventaLocal is { ClaveTerminal.Length: > 0 } local
            ? local.ClaveTerminal
            : NovaCoreESDM.Services.TerminalPago.TerminalPagoClient.ClaveVenta(IdVentaActual, UuidVentaActual);

    /// <summary>
    /// Se va a cobrar en esa terminal. Repetir el mismo importe en la misma
    /// terminal reanuda el cobro anterior, así que es el mismo.
    /// </summary>
    public CobroIncierto MarcarCobroTarjetaIncierto(decimal importe, string terminal = "")
    {
        var cobros = CobrosInciertosDeLaVenta();
        var cobro = cobros.FirstOrDefault(c =>
            c.Terminal == terminal && (c.Importe == importe || terminal == CobroIncierto.MercadoPago));

        if (cobro is not null)
            return cobro;

        cobro = new CobroIncierto { ClaveVenta = ClaveVentaPagosTarjeta, Importe = importe, Terminal = terminal };
        cobros.Add(cobro);
        CobrosInciertosLocal.Guardar(cobro);
        return cobro;
    }

    /// <summary>Se va a cobrar con Mercado Pago: se anota también qué pagos ya tenía la venta.</summary>
    public async Task MarcarCobroMercadoPagoAsync(decimal importe)
    {
        if (HayCobroMercadoPagoIncierto)
            return;

        var cobro = MarcarCobroTarjetaIncierto(importe, CobroIncierto.MercadoPago);

        if (MontoPagadoActual <= 0)
            cobro.UltimoPagoAntes = 0;
        else if (await _ventasService.ObtenerPagosVentaAsync(IdVentaActual) is { Res: 1, Data: { } data })
            cobro.UltimoPagoAntes = data.Pagos.Select(p => p.IdPago).DefaultIfEmpty(0).Max();

        CobrosInciertosLocal.Guardar(cobro);
    }

    /// <summary>Ese cobro ya no está en duda: quedó registrado o la terminal contestó que no cobró.</summary>
    public void QuitarCobroTarjetaIncierto(CobroIncierto cobro)
    {
        CobrosInciertosDeLaVenta().RemoveAll(c => c.Id == cobro.Id);
        CobrosInciertosLocal.Quitar(cobro.Id);
    }

    public void QuitarCobroMercadoPagoIncierto()
    {
        foreach (var cobro in CobrosInciertosDeLaVenta().Where(c => c.Terminal == CobroIncierto.MercadoPago).ToList())
            QuitarCobroTarjetaIncierto(cobro);
    }

    /// <summary>La venta se terminó: ya no queda ninguno en duda.</summary>
    private void QuitarCobrosInciertosDeLaVenta()
    {
        if (!HayCobroTarjetaIncierto)
            return;

        CobrosInciertosLocal.QuitarDeVenta(_claveCobrosInciertosLeida);
        _cobrosInciertos = new();
    }

    /// <summary>
    /// La venta del servidor pasó a la caja: sus cobros la siguen con la clave nueva.
    /// </summary>
    private void MoverCobrosInciertos(List<CobroIncierto> cobros)
    {
        _claveCobrosInciertosLeida = ClaveVentaPagosTarjeta;
        _cobrosInciertos = cobros;

        foreach (var cobro in cobros)
        {
            cobro.ClaveVenta = _claveCobrosInciertosLeida;
            CobrosInciertosLocal.Guardar(cobro);
        }
    }

    /// <summary>
    /// Quita los cobros que ya aparecen registrados en la venta (la respuesta
    /// se perdió pero sí quedaron). Se busca el pago de ese cobro, no solo que
    /// haya subido lo pagado. Si no se puede consultar, siguen en duda.
    /// </summary>
    public async Task RevisarCobrosInciertosAsync()
    {
        var cobros = CobrosInciertosDeLaVenta().ToList();

        if (cobros.Count == 0)
            return;

        if (_ventaLocal is { } local)
        {
            foreach (var cobro in cobros.Where(c => local.Pagos.Any(p =>
                         NovaCoreESDM.Services.TerminalPago.TerminalPagoClient.TraeReferencia(p.Referencia, c.Referencia))))
                QuitarCobroTarjetaIncierto(cobro);

            return;
        }

        if (!ConexionService.EstaEnLinea ||
            !cobros.Any(c => c.Referencia.Length > 0 || c.UltimoPagoAntes is not null))
            return;

        try
        {
            if (await _ventasService.ObtenerPagosVentaAsync(IdVentaActual) is not { Res: 1, Data: { } data })
                return;

            var vigentes = data.Pagos.Where(p => p.EsVigente).ToList();

            foreach (var cobro in cobros)
            {
                // Mercado Pago lo registra el servidor con el número de pago como referencia.
                var registrado = cobro.Terminal == CobroIncierto.MercadoPago
                    ? cobro.UltimoPagoAntes is { } ultimo && vigentes.Any(p =>
                        p.IdPago > ultimo &&
                        p.IdFormaPago is FormasPagoPos.TarjetaCredito or FormasPagoPos.TarjetaDebito &&
                        p.Importe == cobro.Importe &&
                        p.Referencia is { Length: > 0 } r && r.All(char.IsDigit))
                    : vigentes.Any(p =>
                        NovaCoreESDM.Services.TerminalPago.TerminalPagoClient.TraeReferencia(p.Referencia, cobro.Referencia));

                if (registrado)
                    QuitarCobroTarjetaIncierto(cobro);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"REVISAR COBROS SIN CONFIRMAR: {ex.Message}");
        }
    }

    // Venta cuyo último pago no se confirmó: la marca es de ESA venta y no
    // detiene a la siguiente.
    private string? _clavePagoSinConfirmar;

    private bool PagoSinConfirmar
    {
        get => _clavePagoSinConfirmar is not null && _clavePagoSinConfirmar == ClaveVentaPagosTarjeta;
        set => _clavePagoSinConfirmar = value ? ClaveVentaPagosTarjeta : null;
    }

    /// <summary>
    /// Un cobro pudo quedar registrado en el servidor: no se cobra nada más
    /// hasta volver a leer la venta (<see cref="VerificarPagoSinConfirmarAsync"/>).
    /// </summary>
    public void MarcarPagoSinConfirmar() => PagoSinConfirmar = true;


    /// <summary>Terminales de esta caja (vacía si no hay catálogo: se cobra como antes).</summary>
    public Task<List<TerminalBancariaCaja>> ObtenerTerminalesBancariasAsync() =>
        TerminalesBancariasService.ObtenerAsync(PosSession.IdCaja);


    private TicketPagoTarjeta AgregarPagoTarjetaTicket(
        TerminalBancariaCaja? terminal,
        string? autorizacion,
        string? ultimosDigitos,
        decimal importe,
        bool esDebito,
        string? nombreTerminal = null,
        DetalleTarjetaPago? pagare = null,
        string? nombreCliente = null)
    {
        var linea = new TicketPagoTarjeta
        {
            Terminal = terminal?.TextoCorto ?? (nombreTerminal ?? string.Empty).Trim().ToUpperInvariant(),
            Autorizacion = (autorizacion ?? string.Empty).Trim(),
            UltimosDigitos = (ultimosDigitos ?? string.Empty).Trim(),
            EsDebito = esDebito,
            Importe = importe,
            Pagare = pagare,
            NombreCliente = NormalizarNombreCliente(nombreCliente) ?? string.Empty
        };

        if (_ventaPagosTarjetaTicket != ClaveVentaPagosTarjeta)
        {
            _pagosTarjetaTicket.Clear();
            _ventaPagosTarjetaTicket = ClaveVentaPagosTarjeta;
        }

        _pagosTarjetaTicket.Add(linea);
        return linea;
    }


    /// <summary>Nombre del cliente del pago con tarjeta: mayúsculas, sin espacios dobles, máx. 120.</summary>
    private static string? NormalizarNombreCliente(string? nombre)
    {
        var limpio = string.Join(' ', (nombre ?? string.Empty)
            .ToUpperInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

        if (limpio.Length == 0)
            return null;

        return limpio.Length > 120 ? limpio[..120] : limpio;
    }


    private void QuitarPagoTarjetaTicket(TicketPagoTarjeta linea) =>
        _pagosTarjetaTicket.Remove(linea);


    /// <summary>
    /// Venta recuperada del disco: los vouchers del ticket se rehacen con los
    /// pagos con tarjeta que ya estaban guardados (la lista vive en memoria).
    /// </summary>
    private void RestaurarPagosTarjetaTicket(VentaOffline venta)
    {
        _pagosTarjetaTicket.Clear();
        _ventaPagosTarjetaTicket = ClaveVentaPagosTarjeta;

        foreach (var pago in venta.Pagos.Where(p =>
                     p.IdFormaPago is FormasPagoPos.TarjetaCredito or FormasPagoPos.TarjetaDebito))
        {
            var (terminal, digitos) = LeerReferenciaTarjeta(pago.Referencia);

            _pagosTarjetaTicket.Add(new TicketPagoTarjeta
            {
                Terminal = terminal,
                Autorizacion = pago.Autorizacion,
                UltimosDigitos = string.IsNullOrWhiteSpace(pago.DetalleTarjeta?.Ultimos4)
                    ? digitos
                    : pago.DetalleTarjeta!.Ultimos4!.Trim(),
                EsDebito = pago.IdFormaPago == FormasPagoPos.TarjetaDebito,
                Importe = pago.Importe,
                Pagare = pago.DetalleTarjeta,
                NombreCliente = pago.NombreCliente ?? string.Empty
            });
        }
    }

    /// <summary>
    /// Terminal y últimos 4 dígitos de la referencia con que se guardó el pago:
    /// «BBVA AFIL ***8793 · TARJETA ****1234 (…)», «BBVA REF x TARJ ****1234 (…)»
    /// o «BBVA TERM x (…)».
    /// </summary>
    private static (string Terminal, string UltimosDigitos) LeerReferenciaTarjeta(string? referencia)
    {
        var texto = referencia ?? string.Empty;
        var terminal = Regex.Match(texto, @"^(.+?)(?: · TARJETA | · TERMINAL EXTERNA| REF | TERM )");
        var digitos = Regex.Match(texto, @"TARJ(?:ETA)? \*{4}(\d+)");

        return (terminal.Success ? terminal.Groups[1].Value.Trim() : string.Empty,
                digitos.Success ? digitos.Groups[1].Value : string.Empty);
    }


    /// <summary>
    /// Copia para el ticket de la venta que se está terminando. Solo los de
    /// ESTA venta; la lista se vacía para la siguiente.
    /// </summary>
    private List<TicketPagoTarjeta> PagosTarjetaParaTicket()
    {
        var copia = _pagosTarjetaTicket.ToList();

        _pagosTarjetaTicket.Clear();
        _ventaPagosTarjetaTicket = string.Empty;

        return copia;
    }
}
