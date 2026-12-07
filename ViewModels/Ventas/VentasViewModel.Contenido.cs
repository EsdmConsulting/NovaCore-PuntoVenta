using System;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Cuánto contiene un renglón de Caja, Bulto, etc. (por ejemplo, una caja
/// que trae 8 KG en vez de 10). Solo vale para esta venta, no pide
/// contraseña y el servidor deja registro de quién lo cambió. El precio se
/// ajusta en proporción y la existencia se descuenta con el contenido nuevo.
/// </summary>
public partial class VentasViewModel
{
    /// <summary>VentasView pide el contenido nuevo (campo numérico).</summary>
    public event Action<DetalleVenta>? SolicitarCambioContenido;

    /// <summary>Mismo tope que el servidor.</summary>
    public const decimal ContenidoMaximo = 1_000_000m;


    /// <summary>
    /// Datos del catálogo que necesita «Contiene: …»: factor de la
    /// presentación, si es la base y la unidad de la base.
    /// </summary>
    private void MarcarContenidoCatalogo(DetalleVenta detalle)
    {
        var presentaciones = _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == detalle.Producto.Id)?
            .Presentaciones?
            .Where(p => p is not null)
            .ToList();

        var presentacion = presentaciones?
            .FirstOrDefault(p => p.Id == detalle.Producto.IdPresentacion);

        if (presentacion is null)
        {
            // Sin catálogo no se sabe si es la base: no se ofrece el cambio.
            detalle.EsPresentacionBase = true;
            detalle.FactorCatalogo = 0m;
            return;
        }

        var baseCatalogo = presentaciones!.FirstOrDefault(p => p.EsBase);

        detalle.UnidadBase =
            (baseCatalogo?.UnidadMedida ?? string.Empty).Trim().ToUpperInvariant();

        detalle.EsPresentacionBase = presentacion.EsBase;

        detalle.FactorCatalogo =
            presentacion.FactorConversion > 0m ? presentacion.FactorConversion : 1m;
    }


    [RelayCommand]
    private void CambiarContenido(DetalleVenta? detalle)
    {
        if (detalle is null || !detalle.PuedeCambiarContenido)
            return;

        if (detalle.IdDetalle <= 0 || !HayVentaActiva)
        {
            MensajeError = "El producto todavía no está listo para modificar.";
            return;
        }

        MensajeError = string.Empty;

        SolicitarCambioContenido?.Invoke(detalle);
    }


    /// <summary>La vista confirmó cuánto contiene el renglón.</summary>
    public async Task CambiarContenidoRenglonAsync(
        DetalleVenta detalle,
        decimal contenidoNuevo)
    {
        if (detalle.EstaSincronizando ||
            !detalle.PuedeCambiarContenido)
            return;

        if (contenidoNuevo <= 0m || contenidoNuevo > ContenidoMaximo)
        {
            MensajeError = "El contenido debe ser mayor a 0.";
            return;
        }

        if (contenidoNuevo == detalle.Producto.FactorConversion)
            return;

        MensajeError = string.Empty;

        if (UsarVentaLocal())
        {
            CambiarContenidoLocal(detalle, contenidoNuevo);
            return;
        }

        detalle.EstaSincronizando = true;

        try
        {
            var resultado = await _ventasService.CambiarContenidoAsync(
                IdVentaActual,
                detalle.IdDetalle,
                contenidoNuevo);

            if (resultado.Res != 1)
            {
                // 422 base / valor inválido, 409 promoción: queda como estaba.
                MensajeError = string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible cambiar el contenido."
                    : resultado.Msg;
                return;
            }

            var contenido = resultado.Data?.Contenido;

            var factor =
                contenido?.FactorLinea > 0m ? contenido.FactorLinea :
                resultado.Data?.Detalle?.FactorConversion > 0m ? resultado.Data.Detalle.FactorConversion :
                contenidoNuevo;

            if (contenido?.FactorCatalogo > 0m)
                detalle.FactorCatalogo = contenido.FactorCatalogo;

            detalle.Producto.CambiarContenido(factor);

            AplicarActualizacionDetalle(detalle, resultado);
        }
        catch (Exception ex)
        {
            MensajeError = $"No fue posible cambiar el contenido: {ex.Message}";
        }
        finally
        {
            detalle.EstaSincronizando = false;
        }
    }


    /// <summary>
    /// Sin conexión: igual que el servidor. El precio va en proporción
    /// (caja de 6 a $816 que trae 5 = $680) y la existencia se valida con
    /// cantidad × contenido nuevo. Al sincronizar va factor_modificado.
    /// </summary>
    private void CambiarContenidoLocal(DetalleVenta detalle, decimal contenidoNuevo)
    {
        if (BloquearPorPagosLocales())
            return;

        var factorAnterior = detalle.Producto.FactorConversion > 0m
            ? detalle.Producto.FactorConversion
            : 1m;

        var precioAnterior = detalle.PrecioUnitario;

        detalle.Producto.CambiarContenido(contenidoNuevo);

        if (!ValidarExistenciaLocal(detalle, detalle.Cantidad, out var mensaje))
        {
            // No alcanza la existencia con el contenido nuevo.
            detalle.Producto.CambiarContenido(factorAnterior);
            MensajeError = mensaje;
            return;
        }

        var precioNuevo = Math.Round(
            precioAnterior / factorAnterior * contenidoNuevo,
            2,
            MidpointRounding.AwayFromZero);

        detalle.Producto.Precio = precioNuevo;
        detalle.PrecioUnitario = precioNuevo;

        ActualizarLimiteLocal(detalle);
        GuardarBorradorLocal();
        ActualizarTotales();
        MensajeError = string.Empty;
    }
}
