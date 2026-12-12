using System;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Facturacion;
using NovaCoreESDM.Models.Tickets;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Fase 3: la venta con factura se timbra al cobrar. La venta YA está
/// finalizada; si el SAT/PAC falla la factura queda pendiente y el ticket
/// sale igual (con el aviso), nunca se revierte el cobro.
/// </summary>
public partial class VentasViewModel
{
    private async Task FacturarSiAplicaAsync(int idVenta, bool requiereFactura, TicketVenta ticket)
    {
        if (!requiereFactura || idVenta <= 0 || SolicitarFactura is null)
            return;

        try
        {
            var factura = await SolicitarFactura(idVenta, ticket.FolioTicket, ticket.Total);
            AplicarFactura(ticket, factura);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"VENTA COBRADA, PERO FALLÓ LA VENTANA DE FACTURA: {ex.Message}");
            ticket.FacturaPendiente = true;
        }
    }


    /// <summary>Pasa los datos fiscales al ticket (también lo usa la reimpresión).</summary>
    public static void AplicarFactura(TicketVenta ticket, ResultadoFactura? factura)
    {
        if (factura is null)
            return;

        if (factura.EsTimbrada)
        {
            ticket.FacturaSerieFolio = factura.SerieFolio ?? string.Empty;
            ticket.FacturaUuid = factura.Uuid ?? string.Empty;
            ticket.FacturaFechaTimbrado = factura.FechaTimbrado ?? string.Empty;
            ticket.FacturaSelloCorto = factura.SelloCorto ?? string.Empty;

            // El QR del ticket lleva a la verificación del SAT en vez del portal.
            if (!string.IsNullOrWhiteSpace(factura.UrlVerificacion))
                ticket.ContenidoQr = factura.UrlVerificacion;
        }
        else
        {
            ticket.FacturaPendiente = true;
        }
    }
}
