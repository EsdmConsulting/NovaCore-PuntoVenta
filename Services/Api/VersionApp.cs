using System;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace NovaCoreESDM.Services.Api;

/// <summary>
/// Versión y fecha de compilación del ejecutable (se ven en el título y en el
/// login). Sirve para saber, a simple vista, qué ejecutable se abrió en cada
/// caja: si dice una fecha vieja, se está abriendo una copia anterior.
/// </summary>
public static class VersionApp
{
    private static readonly Assembly Ensamblado = typeof(VersionApp).Assembly;

    /// <summary>"1.0.0" (sin el sufijo de commit que agrega el SDK).</summary>
    public static string Version { get; } =
        (Ensamblado.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
         ?? Ensamblado.GetName().Version?.ToString(3)
         ?? "0.0.0").Split('+')[0];

    /// <summary>Fecha y hora en que se compiló (hora de la computadora que compiló).</summary>
    public static DateTime? FechaCompilacion { get; } = LeerFecha();

    /// <summary>"v1.0.0" (etiqueta del login y de la pantalla de carga).</summary>
    public static string Etiqueta => $"v{Version}";

    /// <summary>"v1.0.0 · 30/11/2026 14:05".</summary>
    public static string Texto =>
        FechaCompilacion is { } f
            ? $"v{Version} · {f:dd/MM/yyyy HH:mm}"
            : $"v{Version}";

    private static DateTime? LeerFecha()
    {
        var valor = Ensamblado
            .GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "FechaCompilacion")?.Value;

        return DateTime.TryParseExact(valor, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var fecha)
            ? fecha
            : null;
    }
}
