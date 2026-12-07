using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.Models.Ventas;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Cambiar la presentación de un renglón ya agregado (pieza, caja, bulto,
/// kilo…). El servidor mantiene el renglón y la cantidad comercial, mueve lo
/// apartado y no pide autorización (PUT productos/{detalle} con
/// id_presentacion). Sin conexión se cambia en la caja y la venta se
/// sincroniza con la presentación final.
/// </summary>
public partial class VentasViewModel
{
    /// <summary>VentasView abre el selector de presentación en modo «cambiar».</summary>
    public event Action<DetalleVenta, ProductoCatalogo>?
        SolicitarCambioPresentacion;

    private bool _seguimientoPresentacionesIniciado;


    /// <summary>
    /// Marca en cada renglón si su producto tiene otras presentaciones
    /// activas (para mostrar «Cambiar presentación» solo cuando aplica).
    /// </summary>
    private void IniciarSeguimientoPresentaciones()
    {
        if (_seguimientoPresentacionesIniciado)
            return;

        _seguimientoPresentacionesIniciado = true;

        Carrito.CollectionChanged += (_, e) =>
        {
            if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
            {
                foreach (var detalle in e.NewItems.OfType<DetalleVenta>())
                    MarcarVariasPresentaciones(detalle);
            }
        };
    }


    /// <summary>Al cargar el catálogo después del carrito (venta recuperada).</summary>
    private void ActualizarPresentacionesCarrito()
    {
        foreach (var detalle in Carrito)
            MarcarVariasPresentaciones(detalle);
    }


    private void MarcarVariasPresentaciones(DetalleVenta detalle)
    {
        var producto = _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == detalle.Producto.Id);

        detalle.TieneVariasPresentaciones =
            producto?.Presentaciones is { } presentaciones &&
            presentaciones.Count(p => p is not null && p.Estatus == 1) > 1;

        MarcarContenidoCatalogo(detalle);
    }


    [RelayCommand]
    private void CambiarPresentacion(DetalleVenta? detalle)
    {
        if (detalle is null || !detalle.PuedeCambiarPresentacion)
            return;

        if (detalle.IdDetalle <= 0 || !HayVentaActiva)
        {
            MensajeError = "El producto todavía no está listo para modificar.";
            return;
        }

        var producto = _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == detalle.Producto.Id);

        if (producto is null)
        {
            MensajeError = $"No se encontró {detalle.Producto.Nombre} en el catálogo de la caja.";
            return;
        }

        MensajeError = string.Empty;

        SolicitarCambioPresentacion?.Invoke(detalle, producto);
    }


    /// <summary>KG / GRA / GR: se captura peso (cantidad con decimales).</summary>
    public static bool EsUnidadPorPeso(string? unidadMedida) =>
        unidadMedida?.Trim().ToUpperInvariant() is "KG" or "GRA" or "GR";


    /// <summary>
    /// La vista confirmó la presentación nueva del renglón. cantidadNueva
    /// solo cuando se cambia entre peso y pieza (la vista la pidió);
    /// null = se conserva la cantidad.
    /// </summary>
    public async Task CambiarPresentacionRenglonAsync(
        DetalleVenta detalle,
        int idPresentacionNueva,
        decimal? cantidadNueva = null)
    {
        if (cantidadNueva is <= 0)
            return;

        if (detalle.EstaSincronizando ||
            idPresentacionNueva <= 0 ||
            idPresentacionNueva == detalle.Producto.IdPresentacion)
            return;

        var presentacion = _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == detalle.Producto.Id)?
            .Presentaciones?
            .FirstOrDefault(p => p.Id == idPresentacionNueva);

        if (presentacion is null)
        {
            MensajeError = "La presentación no pertenece al producto o no está activa.";
            return;
        }

        MensajeError = string.Empty;

        if (UsarVentaLocal())
        {
            CambiarPresentacionLocal(detalle, presentacion, cantidadNueva);
            return;
        }

        detalle.EstaSincronizando = true;

        try
        {
            var resultado = await _ventasService.CambiarPresentacionAsync(
                IdVentaActual,
                detalle.IdDetalle,
                idPresentacionNueva,
                cantidadNueva);

            if (resultado.Res != 1)
            {
                // 409 existencia / promoción / sin precio, 422 presentación inválida:
                // el renglón se queda como estaba.
                MensajeError = string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible cambiar la presentación."
                    : resultado.Msg;
                return;
            }

            var backend = resultado.Data?.Detalle;

            detalle.Producto.CambiarPresentacion(
                backend?.IdPresentacion > 0 ? backend.IdPresentacion : presentacion.Id,
                presentacion.NombrePresentacion,
                backend?.FactorConversion > 0 ? backend.FactorConversion : presentacion.FactorConversion,
                presentacion.UnidadMedida,
                presentacion.CodigoBarras);

            detalle.UnidadMedida = presentacion.UnidadMedida;

            MarcarContenidoCatalogo(detalle);

            AplicarActualizacionDetalle(detalle, resultado);
        }
        catch (Exception ex)
        {
            MensajeError = $"No fue posible cambiar la presentación: {ex.Message}";
        }
        finally
        {
            detalle.EstaSincronizando = false;
        }
    }


    /// <summary>
    /// Sin conexión: mismo criterio que el servidor. Conserva la cantidad
    /// comercial y el tipo de precio (si la presentación nueva no lo tiene,
    /// o era ESPECIAL, pasa a MENUDEO) y valida la existencia.
    /// </summary>
    private void CambiarPresentacionLocal(
        DetalleVenta detalle,
        PresentacionProducto presentacion,
        decimal? cantidadNueva)
    {
        if (BloquearPorPagosLocales())
            return;

        var tipoActual = detalle.TipoPrecioAplicado?.Trim() ?? string.Empty;

        decimal? precio = null;
        var tipo = "MENUDEO";

        if (tipoActual.Length > 0 &&
            !string.Equals(tipoActual, "ESPECIAL", StringComparison.OrdinalIgnoreCase))
        {
            precio =
                PrecioVigenteLocal(presentacion, tipoActual) ??
                (presentacion.PreciosUnidad ?? new List<PrecioProducto>())
                    .FirstOrDefault(p =>
                        string.Equals(p.TipoPrecio?.Trim(), tipoActual, StringComparison.OrdinalIgnoreCase) &&
                        p.Precio > 0)?
                    .Precio;

            if (precio is not null)
                tipo = tipoActual.ToUpperInvariant();
        }

        precio ??= PrecioVigenteLocal(presentacion, "MENUDEO");

        if (precio is null)
        {
            MensajeError = "La presentación no tiene precio de venta.";
            return;
        }

        var anterior = (
            IdPresentacion: detalle.Producto.IdPresentacion,
            NombrePresentacion: detalle.Producto.NombrePresentacion,
            FactorConversion: detalle.Producto.FactorConversion,
            UnidadMedida: detalle.Producto.UnidadMedida,
            CodigoBarras: detalle.Producto.CodigoBarras,
            UnidadMedidaLinea: detalle.UnidadMedida,
            Cantidad: detalle.Cantidad);

        detalle.Producto.CambiarPresentacion(
            presentacion.Id,
            presentacion.NombrePresentacion,
            presentacion.FactorConversion,
            presentacion.UnidadMedida,
            presentacion.CodigoBarras);

        detalle.UnidadMedida = presentacion.UnidadMedida;

        if (cantidadNueva is { } cantidad)
            detalle.Cantidad = cantidad;

        if (!ValidarExistenciaLocal(detalle, detalle.Cantidad, out var mensaje))
        {
            // No alcanza con la presentación nueva: se regresa la anterior.
            detalle.Producto.CambiarPresentacion(
                anterior.IdPresentacion,
                anterior.NombrePresentacion,
                anterior.FactorConversion,
                anterior.UnidadMedida,
                anterior.CodigoBarras);

            detalle.UnidadMedida = anterior.UnidadMedidaLinea;
            detalle.Cantidad = anterior.Cantidad;
            MensajeError = mensaje;
            return;
        }

        detalle.Producto.Precio = precio.Value;
        detalle.PrecioUnitario = precio.Value;
        detalle.PrecioAutomatico = true;
        detalle.TipoPrecioAplicado = tipo;
        detalle.IdPrecioAplicado = null;

        MarcarContenidoCatalogo(detalle);

        ActualizarLimiteLocal(detalle);
        GuardarBorradorLocal();
        ActualizarTotales();
        MensajeError = string.Empty;
    }
}
