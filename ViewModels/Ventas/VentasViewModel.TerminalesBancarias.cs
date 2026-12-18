using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Models.Ventas;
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


    /// <summary>Copia para el ticket de la venta que se está terminando.</summary>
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
