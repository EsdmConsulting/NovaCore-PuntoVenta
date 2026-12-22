using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Ventas;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>Un pago ya registrado en la venta (para mostrarlo al dividir el cobro).</summary>
public sealed class PagoRegistradoVenta
{
    public string Metodo { get; init; } = string.Empty;
    public decimal Importe { get; init; }

    public string Texto => $"✓ {Metodo} ${Importe:N2}";
}


/// <summary>
/// Cobro con varios métodos de pago: la ventana de cobro pregunta cuánto se
/// paga con cada método (por defecto, todo lo que falta) y lleva la lista de
/// los pagos ya registrados. Los pagos se registran uno por uno, igual que
/// antes (con y sin internet).
/// </summary>
public partial class VentasViewModel
{
    public ObservableCollection<PagoRegistradoVenta> PagosRegistrados { get; } = new();

    public string TextoPagosRegistrados =>
        string.Join("   ", PagosRegistrados.Select(p => p.Texto));


    /// <summary>Se llama cuando un método de pago terminó y subió lo pagado.</summary>
    public void AgregarPagoRegistrado(string metodo, decimal importe)
    {
        if (importe <= 0m)
            return;

        PagosRegistrados.Add(new PagoRegistradoVenta { Metodo = metodo, Importe = importe });
        OnPropertyChanged(nameof(TextoPagosRegistrados));
    }


    private void LimpiarPagosRegistrados()
    {
        _pagosTarjetaTicket.Clear();

        if (PagosRegistrados.Count == 0)
            return;

        PagosRegistrados.Clear();
        OnPropertyChanged(nameof(TextoPagosRegistrados));
    }


    // =========================================================
    // QUITAR UN PAGO REGISTRADO POR ERROR (SQL 254)
    // =========================================================
    //
    // Ej.: se capturó una parte en efectivo y el cliente paga todo con
    // tarjeta. El pago queda CANCELADO en el servidor (no se borra) y el
    // saldo vuelve a subir. Solo con internet y antes de terminar la venta;
    // el servidor valida que sea la cajera del turno de esta caja.
    // =========================================================

    /// <summary>Pagos del ticket según el servidor (null = no se pudieron consultar).</summary>
    public async Task<List<PagoVenta>?> ObtenerPagosServidorAsync()
    {
        if (IdVentaActual <= 0 || EsVentaSinConexion || !Services.Offline.ConexionService.EstaEnLinea)
            return null;

        var r = await _ventasService.ObtenerPagosVentaAsync(IdVentaActual);
        return r.Res == 1 && r.Data is not null ? r.Data.Pagos : null;
    }


    /// <summary>
    /// Quita el pago. null = se quitó; si no, el motivo para mostrar.
    /// </summary>
    public async Task<string?> QuitarPagoAsync(PagoVenta pago, string motivo)
    {
        if (EsVentaSinConexion || !Services.Offline.ConexionService.EstaEnLinea)
            return "Para quitar un pago se necesita internet.";

        if (IdVentaActual <= 0)
            return "No hay una venta para modificar.";

        var r = await _ventasService.CancelarPagoVentaAsync(IdVentaActual, pago.IdPago, motivo);

        if (r.Res != 1 || r.Data is null)
            return string.IsNullOrWhiteSpace(r.Msg) ? "No fue posible quitar el pago." : r.Msg;

        // Lo pagado sale del servidor (no se resta a mano).
        MontoPagadoActual = r.Data.MontoPagado;

        // La lista local de pagos y los vouchers del ticket se rehacen
        // con lo que quedó vigente.
        PagosRegistrados.Clear();
        foreach (var vigente in r.Data.Pagos.Where(p => p.EsVigente))
            PagosRegistrados.Add(new PagoRegistradoVenta { Metodo = vigente.FormaPago, Importe = vigente.Importe });
        OnPropertyChanged(nameof(TextoPagosRegistrados));

        if (pago.IdFormaPago is FormasPagoPos.TarjetaCredito or FormasPagoPos.TarjetaDebito)
        {
            var voucher = _pagosTarjetaTicket.FirstOrDefault(t =>
                t.Importe == pago.Importe &&
                string.Equals(t.Autorizacion, (pago.Autorizacion ?? string.Empty).Trim(), System.StringComparison.OrdinalIgnoreCase));
            if (voucher is not null)
                QuitarPagoTarjetaTicket(voucher);
        }

        MensajeError = string.Empty;
        return null;
    }


    /// <summary>Nombre del método para la lista de pagos.</summary>
    public static string NombreMetodoPago(string? metodo) =>
        metodo switch
        {
            "EFECTIVO" => "Efectivo",
            "TARJETA" or "TARJETA_MERCADOPAGO" => "Tarjeta",
            "TRANSFERENCIA" => "Transferencia",
            "DEPOSITO" => "Depósito",
            "CREDITO" => "Crédito",
            "SALDO" => "Saldo",
            _ => metodo ?? "Pago"
        };
}
