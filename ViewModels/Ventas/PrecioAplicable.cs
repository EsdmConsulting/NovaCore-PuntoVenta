using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NovaCoreESDM.Models.Productos;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Qué precio se cobra al agregar (o al cambiar a) una presentación, con la
/// misma regla que el servidor y la venta sin conexión:
///  · al cambiar la presentación de un renglón se conserva su tipo de precio
///    (ESPECIAL o si la presentación no lo tiene → MENUDEO);
///  · al agregar: el predeterminado de la sucursal si sigue vigente; si no,
///    MENUDEO.
/// Incluye los precios derivados (Id 0, Origen DERIVADO) del catálogo.
/// </summary>
public static class PrecioAplicable
{
    public static (string Tipo, decimal Precio)? Resolver(
        PresentacionProducto presentacion,
        string? tipoRenglon = null)
    {
        var tipo = tipoRenglon?.Trim();

        if (!string.IsNullOrEmpty(tipo) &&
            !string.Equals(tipo, "ESPECIAL", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(tipo, "MENUDEO", StringComparison.OrdinalIgnoreCase))
        {
            var precioTipo = Vigente(presentacion, tipo) ?? DeSucursal(presentacion, tipo);

            if (precioTipo is not null)
                return (tipo.ToUpperInvariant(), precioTipo.Value);
        }
        else if (string.IsNullOrEmpty(tipo))
        {
            var predeterminado = presentacion.TipoPrecioPredeterminado?.Trim();

            if (!string.IsNullOrEmpty(predeterminado) &&
                !string.Equals(predeterminado, "MENUDEO", StringComparison.OrdinalIgnoreCase))
            {
                var precioPredeterminado =
                    Vigente(presentacion, predeterminado) ?? DeSucursal(presentacion, predeterminado);

                if (precioPredeterminado is not null)
                    return (predeterminado.ToUpperInvariant(), precioPredeterminado.Value);
            }
        }

        // El del catálogo manda; si no hay, el MENUDEO capturado en la tienda.
        var menudeo = Vigente(presentacion, "MENUDEO") ?? DeSucursal(presentacion, "MENUDEO");

        return menudeo is null ? null : ("MENUDEO", menudeo.Value);
    }


    /// <summary>Los demás tipos con precio vigente (para «otros precios»).</summary>
    public static List<(string Tipo, decimal Precio)> Otros(
        PresentacionProducto presentacion,
        string? excluir)
    {
        return (presentacion.Precios ?? new List<PrecioProducto>())
            .Select(p => p.TipoPrecio?.Trim() ?? string.Empty)
            .Where(t => t.Length > 0 &&
                        !string.Equals(t, excluir, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(t => (Tipo: t.ToUpperInvariant(), Precio: Vigente(presentacion, t)))
            .Where(x => x.Precio is not null)
            .Select(x => (x.Tipo, x.Precio!.Value))
            .OrderByDescending(x => x.Value)
            .ToList();
    }


    /// <summary>Precio vigente hoy de un tipo del catálogo.</summary>
    public static decimal? Vigente(PresentacionProducto presentacion, string tipo)
    {
        var hoy = DateTime.Today;

        return (presentacion.Precios ?? new List<PrecioProducto>())
            .Where(p => string.Equals(p.TipoPrecio?.Trim(), tipo, StringComparison.OrdinalIgnoreCase))
            .Where(p => p.Estatus != 3 && p.Precio > 0)
            .Where(p => !DateTime.TryParse(p.FechaInicio, out var inicio) || inicio.Date <= hoy)
            .Where(p => string.IsNullOrWhiteSpace(p.FechaFin) ||
                        !DateTime.TryParse(p.FechaFin, out var fin) || fin.Date >= hoy)
            .OrderByDescending(p => DateTime.TryParse(p.FechaInicio, out var inicio) ? inicio : DateTime.MinValue)
            .ThenByDescending(p => p.Id)
            .FirstOrDefault()?
            .Precio;
    }


    /// <summary>Precio creado en la sucursal (SQL 160).</summary>
    private static decimal? DeSucursal(PresentacionProducto presentacion, string tipo) =>
        (presentacion.PreciosUnidad ?? new List<PrecioProducto>())
            .FirstOrDefault(p =>
                string.Equals(p.TipoPrecio?.Trim(), tipo, StringComparison.OrdinalIgnoreCase) &&
                p.Precio > 0)?
            .Precio;


    /// <summary>MENUDEO → Menudeo.</summary>
    public static string NombreTipo(string tipo) =>
        CultureInfo.GetCultureInfo("es-MX").TextInfo.ToTitleCase(tipo.Trim().ToLowerInvariant());
}
