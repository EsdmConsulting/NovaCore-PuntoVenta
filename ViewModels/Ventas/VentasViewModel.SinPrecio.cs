using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Producto sin precio en la tienda: el servidor responde 409 SIN_PRECIO,
/// el cajero escribe el precio (sin clave; el servidor registra quién) y se
/// reenvía el mismo POST con precio_capturado. Queda como MENUDEO de la
/// tienda para las siguientes ventas. Sin conexión no se puede vender.
/// </summary>
public partial class VentasViewModel
{
    /// <summary>Mismo tope que el servidor (422 «demasiado alto»).</summary>
    public const decimal PrecioCapturadoMaximo = 500_000m;

    /// <summary>
    /// La vista pide el precio: (producto, presentación, mensaje de error
    /// anterior o null) → importe, o null si el cajero canceló.
    /// </summary>
    public Func<string, string, string?, Task<decimal?>>? CapturarPrecioSinCatalogo { get; set; }


    /// <summary>
    /// Si el servidor pidió precio, lo pregunta y reenvía hasta que entra,
    /// el cajero cancela o el error ya no es de precio.
    /// </summary>
    private async Task<AgregarProductoVentaResponse> ReintentarConPrecioCapturadoAsync(
        AgregarProductoVentaResponse resultado,
        AgregarProductoVentaRequest request,
        string producto,
        string presentacion)
    {
        if (!resultado.EsSinPrecio || CapturarPrecioSinCatalogo is null)
            return resultado;

        string? error = null;

        while (true)
        {
            var importe = await CapturarPrecioSinCatalogo(producto, presentacion, error);

            if (importe is null or <= 0m)
            {
                return new AgregarProductoVentaResponse
                {
                    Res = 0,
                    Msg = $"No se agregó {producto}: no tiene precio de venta en esta tienda."
                };
            }

            request.PrecioCapturado = Math.Round(importe.Value, 2, MidpointRounding.AwayFromZero);

            var reintento = await _ventasService.AgregarProductoAsync(IdVentaActual, request);

            if (reintento.Res == 1 && reintento.Data is not null)
            {
                RegistrarPrecioCapturadoLocal(
                    request.IdProducto,
                    request.IdPresentacion,
                    request.PrecioCapturado.Value);

                return reintento;
            }

            // Sin internet, o un error que no es del precio (existencia…): se sale.
            // Solo se vuelve a preguntar si el problema es el importe escrito
            // (SIN_PRECIO otra vez o 422 «El precio capturado es demasiado alto»).
            var esDePrecio =
                reintento.EsSinPrecio ||
                string.Equals(reintento.Codigo, "PRECIO_INVALIDO", StringComparison.OrdinalIgnoreCase) ||
                // Servidor anterior sin código en el 422.
                (string.IsNullOrWhiteSpace(reintento.Codigo) &&
                 (reintento.Msg?.Contains("precio capturado", StringComparison.OrdinalIgnoreCase) ?? false));

            if (!ConexionService.EstaEnLinea)
            {
                // Puede que el servidor sí lo haya guardado: al volver el internet
                // la venta se recarga tal como quedó allá.
                reintento.Res = 0;
                reintento.Msg =
                    $"Se perdió la conexión al guardar el precio de {producto}. " +
                    "Revisa la venta cuando regrese el internet y vuelve a agregarlo si no aparece.";
                return reintento;
            }

            if (!esDePrecio)
                return reintento;

            error = string.IsNullOrWhiteSpace(reintento.Msg)
                ? "El servidor no aceptó el precio."
                : reintento.Msg;
        }
    }


    /// <summary>
    /// La copia del catálogo ya trae el precio capturado (MENUDEO de la
    /// tienda): el selector lo muestra y sin conexión también se puede vender.
    /// </summary>
    private void RegistrarPrecioCapturadoLocal(int idProducto, int idPresentacion, decimal precio)
    {
        var presentacion = _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == idProducto)?
            .Presentaciones?
            .FirstOrDefault(p => p.Id == idPresentacion);

        if (presentacion is null)
            return;

        presentacion.PreciosUnidad ??= new List<PrecioProducto>();

        presentacion.PreciosUnidad.RemoveAll(p =>
            string.Equals(p.TipoPrecio?.Trim(), "MENUDEO", StringComparison.OrdinalIgnoreCase));

        presentacion.PreciosUnidad.Add(new PrecioProducto
        {
            TipoPrecio = "MENUDEO",
            Precio = precio,
            Estatus = 1,
            FechaInicio = DateTime.Today.ToString("yyyy-MM-dd")
        });
    }
}
