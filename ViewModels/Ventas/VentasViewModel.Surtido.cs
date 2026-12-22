using System;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Services.Printing;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Pedido de mayoreo enviado desde otra caja: al cobrarlo se imprime,
/// además del ticket del cliente, la orden de surtido para almacén
/// (sin precios, con alias, lugar de entrega, observaciones y código
/// SURT-&lt;id_venta&gt;).
/// </summary>
public partial class VentasViewModel
{
    private int _idVentaEnvio;

    /// <summary>Datos del envío de la venta en curso (null = venta directa).</summary>
    public EnvioVenta? EnvioActual { get; private set; }


    /// <summary>
    /// Guarda el envío de la venta cargada. Si el servidor no lo manda se
    /// conserva el que ya se tenía de esa misma venta (Cobro de tickets).
    /// </summary>
    public void AsignarEnvio(int idVenta, EnvioVenta? envio)
    {
        if (envio is not null)
        {
            EnvioActual = envio;
            _idVentaEnvio = idVenta;
        }
        else if (_idVentaEnvio != idVenta)
        {
            EnvioActual = null;
            _idVentaEnvio = 0;
        }
    }


    /// <summary>
    /// Nombre del cliente de la venta en curso: el alias que dejó mostrador
    /// en el envío (F6) o el cliente elegido que no sea el genérico. Vacío si
    /// no hay ninguno.
    /// </summary>
    public string NombreClienteVenta()
    {
        if (EnvioActual is { } envio && _idVentaEnvio == IdVentaActual && IdVentaActual > 0 &&
            !string.IsNullOrWhiteSpace(envio.Alias))
            return envio.Alias.Trim();

        return ClientePosSeleccionado is { TieneRfcGenerico: false } elegido &&
               !string.IsNullOrWhiteSpace(elegido.Nombre)
            ? elegido.Nombre.Trim()
            : string.Empty;
    }


    // Ubicación por producto de la venta cargada del servidor (para el surtido).
    private readonly System.Collections.Generic.Dictionary<int, string> _ubicaciones = new();


    private void GuardarUbicaciones(System.Collections.Generic.IEnumerable<NovaCoreESDM.Models.Ventas.VentaActualDetalle> detalles)
    {
        _ubicaciones.Clear();

        foreach (var detalle in detalles)
            if (!string.IsNullOrWhiteSpace(detalle.Ubicacion))
                _ubicaciones[detalle.IdProducto] = detalle.Ubicacion.Trim();
    }


    private string? UbicacionDe(int idProducto) =>
        _ubicaciones.TryGetValue(idProducto, out var ubicacion) ? ubicacion : null;


    private async Task ImprimirSurtidoSiAplicaAsync(TicketVenta ticket)
    {
        var envio = EnvioActual;

        if (envio is null || _idVentaEnvio != IdVentaActual || IdVentaActual <= 0)
            return;

        // Por equipo (Configuración): si está apagado, la orden de surtido
        // no sale al cobrar; se imprime cuando se necesite desde Reimpresión.
        try
        {
            if (!new NovaCoreESDM.Services.Configuration.TicketFormatConfigurationService().Obtener().ImprimirOrdenSurtido)
                return;
        }
        catch
        {
            return;
        }

        try
        {
            var impreso = await _ticketVentaService.ImprimirSurtidoAsync(
                new TicketVentaService.DatosSurtido
                {
                    IdVenta = IdVentaActual,
                    FolioTicket = ticket.FolioTicket,
                    NumeroPase = envio.NumeroPase,
                    RequiereFactura = envio.RequiereFactura,
                    // El del envío; si no, el del ticket (cliente elegido o quien transfirió).
                    Cliente = !string.IsNullOrWhiteSpace(envio.Cliente) ? envio.Cliente
                        : !string.IsNullOrWhiteSpace(ticket.NombreClienteImpreso) ? ticket.NombreClienteImpreso
                        : ClientePosSeleccionado?.Nombre ?? string.Empty,
                    Alias = envio.Alias ?? string.Empty,
                    LugarEntrega = envio.LugarEntrega ?? string.Empty,
                    Observaciones = envio.Observaciones ?? string.Empty,
                    Caja = PosSession.CodigoCaja,
                    Cajero = PosSession.NombreUsuario,
                    Vendedor = envio.Vendedor ?? string.Empty,
                    Fecha = ticket.Fecha,
                    Productos = ticket.Productos.ToList()
                });

            if (!impreso)
                _avisoDespuesDeVenta =
                    $"La venta {ticket.FolioTicket} quedó cobrada, pero no se imprimió la orden de surtido. Reimprímela desde Reimpresión (Surtido).";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"VENTA COBRADA, PERO FALLÓ LA ORDEN DE SURTIDO: {ex.Message}");
            _avisoDespuesDeVenta =
                $"La venta {ticket.FolioTicket} quedó cobrada, pero falló la orden de surtido: {ex.Message}";
        }
    }
}
