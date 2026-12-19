using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Printing;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Pedido por anticipado (especificación Luis Fer, requerimiento 2): el
/// capturista guarda la venta para surtirla antes de que el cliente pague.
/// Queda en la bandeja de pedidos de todas las cajas que cobran de la
/// sucursal (pestaña en «Cobro de tickets»), con el inventario apartado y
/// fuera del corte hasta que se cobra. Se imprime aquí la orden de surtido.
///
/// Teclas: F7 en la caja que solo vende; en la caja que cobra F7 sigue
/// siendo el abono a crédito, así que el pedido va en Shift+F7 (y botón).
/// </summary>
public partial class VentasViewModel
{
    /// <summary>La vista pide la referencia del cliente (null = canceló).</summary>
    public Func<string, Task<(string Referencia, string Telefono, string Nota)?>>? SolicitarDatosPedido { get; set; }

    public string TeclaPedidoAnticipado => PosSession.CajaSoloVende || EsTecladoSan ? "F7" : "Shift+F7";

    private bool _guardandoPedido;


    [RelayCommand]
    private async Task GuardarPedidoAnticipadoAsync()
    {
        MensajeError = string.Empty;

        // Caja rápida: solo vende y cobra al momento.
        if (ModoCajaRapida)
            return;

        if (_guardandoPedido || _enviandoACobro)
            return;

        if (Carrito.Count == 0 || !HayVentaActiva)
        {
            MensajeError = "No hay productos para guardar el pedido.";
            return;
        }

        if (IdVentaACobrar > 0)
        {
            MensajeError = "Este ticket se está cobrando: no se puede guardar como pedido.";
            return;
        }

        if (EstaProcesandoVenta || Carrito.Any(d => d.EstaSincronizando))
        {
            MensajeError = "Espera un momento: se está registrando el último producto.";
            return;
        }

        if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        {
            MensajeError =
                "Para guardar un pedido por anticipado se necesita internet. " +
                "La venta queda guardada en esta caja; cuando regrese la conexión podrás guardarla.";
            return;
        }

        if (MontoPagadoActual > 0m)
        {
            MensajeError = "Esta venta ya tiene un pago registrado; termina de cobrarla aquí.";
            return;
        }

        if (SolicitarDatosPedido is null)
            return;

        var datosPedido = await SolicitarDatosPedido(ClientePosSeleccionado?.Nombre ?? string.Empty);

        if (datosPedido is null)
            return;

        var (referencia, telefono, nota) = datosPedido.Value;

        _guardandoPedido = true;
        EstaProcesandoVenta = true;

        try
        {
            // Lo que se imprime (antes de limpiar la venta).
            var productos = Carrito
                .Select(d => new TicketVentaDetalle
                {
                    Producto = d.Producto.Nombre,
                    Presentacion = d.TextoPresentacion,
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario,
                    Importe = d.Importe
                })
                .ToList();

            var total = Total;

            var guardado = await _cobroTicketsService.GuardarPedidoAnticipadoAsync(IdVentaActual, new PedidoAnticipadoRequest
            {
                ClienteReferencia = referencia,
                Telefono = string.IsNullOrWhiteSpace(telefono) ? null : telefono,
                Observaciones = string.IsNullOrWhiteSpace(nota) ? null : nota,
                IdCliente = ClientePosSeleccionado?.Id > 0 ? ClientePosSeleccionado.Id : null
            });

            if (!guardado.Ok || guardado.Data is null)
            {
                var mensaje = guardado.Msg ?? "No fue posible guardar el pedido.";

                // Pudo quedar guardado aunque no llegó la respuesta: se vuelve a leer.
                EstaProcesandoVenta = false;
                await CargarVentaActualAsync();

                MensajeError = Carrito.Count == 0
                    ? "El pedido sí se guardó y ya está en la bandeja de pedidos de las cajas, pero no llegó la respuesta para imprimir la orden de surtido."
                    : mensaje;
                return;
            }

            var datos = guardado.Data;
            var numero = string.IsNullOrWhiteSpace(datos.NumeroPase) ? datos.IdVenta.ToString() : datos.NumeroPase;

            var impreso = false;
            var motivoSinImprimir = string.Empty;

            try
            {
                impreso = await _ticketVentaService.ImprimirPedidoAnticipadoAsync(new TicketVentaService.DatosPedidoAnticipado
                {
                    NumeroPedido = numero,
                    CodigoPase = string.IsNullOrWhiteSpace(datos.CodigoPase) ? $"PASE-{datos.IdVenta}" : datos.CodigoPase,
                    ClienteReferencia = datos.ClienteReferencia ?? referencia,
                    Telefono = telefono,
                    Nota = nota,
                    Capturista = PosSession.NombreUsuario,
                    Terminal = PosSession.CodigoCaja,
                    Total = datos.Total > 0m ? datos.Total : total,
                    Fecha = DateTime.Now,
                    Productos = productos
                });
            }
            catch (Exception ex)
            {
                Console.WriteLine($"PEDIDO GUARDADO PERO NO IMPRESO: {ex.Message}");
                motivoSinImprimir = ex is ImpresoraNoConfiguradaException
                    ? " (no hay impresora configurada en este equipo: Configuración > Impresora)"
                    : string.Empty;
            }

            // El pedido ya está en la bandeja: esta caja queda lista para el siguiente cliente.
            LimpiarVentaEnviada();

            MostrarAviso(
                $"Pedido {numero} guardado para surtir · {referencia} · ${(datos.Total > 0m ? datos.Total : total):N2}" +
                (impreso
                    ? string.Empty
                    : $". No se pudo imprimir la orden de surtido{motivoSinImprimir}."));
        }
        catch (Exception ex)
        {
            MensajeError = $"No fue posible guardar el pedido: {ex.Message}";
        }
        finally
        {
            EstaProcesandoVenta = false;
            _guardandoPedido = false;
        }
    }
}
