using System;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Pago con el saldo (monedero) de un cliente. Se combina con las demás
/// formas de pago: lo que no alcance se cobra en la siguiente vuelta.
/// Solo con internet: el servidor descuenta el saldo en la misma
/// transacción del pago (así no se gasta dos veces).
/// </summary>
public partial class VentasViewModel
{
    // Para el ticket: lo pagado con saldo en esta venta y lo que le quedó.
    private int _idVentaSaldoTicket;
    private decimal _pagadoConSaldoTicket;
    private string? _clienteSaldoTicket;
    private decimal? _saldoRestanteTicket;


    public async Task<bool> RegistrarPagoSaldoAsync(
        decimal importe,
        int idCliente,
        string nombreCliente)
    {
        if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        {
            MensajeError = "Para pagar con saldo se necesita internet.";
            return false;
        }

        if (_pagoSinConfirmar)
        {
            MensajeError =
                "El último pago no se pudo confirmar. Vuelve a presionar Cobrar para verificar la venta antes de cobrar otra vez.";
            return false;
        }

        if (IdVentaActual <= 0)
        {
            MensajeError = "No existe una venta activa.";
            return false;
        }

        if (importe <= 0 || idCliente <= 0)
        {
            MensajeError = "El pago con saldo no es válido.";
            return false;
        }

        if (EstaProcesandoVenta)
            return false;

        EstaProcesandoVenta = true;
        MensajeError = string.Empty;

        try
        {
            var resultado = await _ventasService.RegistrarPagoSaldoAsync(
                IdVentaActual,
                new PagoSaldoRequest
                {
                    UuidOperacion = Guid.NewGuid().ToString(),
                    IdCliente = idCliente,
                    Importe = importe
                });

            if (resultado.Res != 1 || resultado.Data is null)
            {
                if (!ConexionService.EstaEnLinea)
                {
                    // No se sabe si el servidor alcanzó a descontar el saldo.
                    _pagoSinConfirmar = true;
                    MensajeError =
                        "Se fue el internet al pagar con saldo y no se pudo confirmar. No lo vuelvas a cobrar: cuando regrese la conexión la venta se recupera sola.";
                    return false;
                }

                // Sin respuesta confirmada: antes del siguiente cobro se
                // recarga la venta del servidor (VerificarPagoSinConfirmarAsync).
                _pagoSinConfirmar = true;
                MensajeError = string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible pagar con el saldo del cliente."
                    : resultado.Msg;
                return false;
            }

            _pagoSinConfirmar = false;

            if (_idVentaSaldoTicket != IdVentaActual)
            {
                _idVentaSaldoTicket = IdVentaActual;
                _pagadoConSaldoTicket = 0m;
            }

            _pagadoConSaldoTicket += resultado.Data.ImporteAplicado > 0 ? resultado.Data.ImporteAplicado : importe;
            _clienteSaldoTicket = resultado.Data.SaldoCliente?.Nombre ?? nombreCliente;
            _saldoRestanteTicket = resultado.Data.SaldoCliente?.SaldoNuevo;

            MontoPagadoActual = resultado.Data.MontoPagado;
            SaldoActual = resultado.Data.Saldo;

            // Pago completo: se termina la venta.
            if (resultado.Data.PagoCompleto || resultado.Data.Saldo <= 0)
                return await FinalizarVentaAsync();

            return true;
        }
        catch (Exception ex)
        {
            _pagoSinConfirmar = true;
            MensajeError = $"No fue posible pagar con saldo: {ex.Message}";
            return false;
        }
        finally
        {
            EstaProcesandoVenta = false;
        }
    }


    /// <summary>Lo pagado con saldo: lo que diga el servidor o lo que se registró en esta caja.</summary>
    private decimal PagadoConSaldoDeEstaVenta(decimal pagadoServidor) =>
        pagadoServidor > 0 ? pagadoServidor : _idVentaSaldoTicket == IdVentaActual ? _pagadoConSaldoTicket : 0m;


    /// <summary>Pasa al ticket lo pagado con saldo de esta venta y lo limpia.</summary>
    private void PasarSaldoAlTicket(NovaCoreESDM.Models.Tickets.TicketVenta ticket, decimal pagadoServidor)
    {
        var pagado = pagadoServidor > 0
            ? pagadoServidor
            : _idVentaSaldoTicket == IdVentaActual ? _pagadoConSaldoTicket : 0m;

        if (pagado > 0)
        {
            ticket.PagadoConSaldo = pagado;
            ticket.ClienteSaldo = _idVentaSaldoTicket == IdVentaActual ? _clienteSaldoTicket : null;
            ticket.SaldoClienteRestante = _idVentaSaldoTicket == IdVentaActual ? _saldoRestanteTicket : null;
        }

        _idVentaSaldoTicket = 0;
        _pagadoConSaldoTicket = 0m;
        _clienteSaldoTicket = null;
        _saldoRestanteTicket = null;
    }
}
