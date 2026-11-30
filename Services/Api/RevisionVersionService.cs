using System;
using System.IO;

namespace NovaCoreESDM.Services.Api;

/// <summary>
/// Evita que en una caja se abra un ejecutable viejo sin notarlo: si el .exe
/// se abrió desde dentro del .zip (Windows lo desempaca en una carpeta
/// temporal que puede ser de una vez anterior), se avisa cómo extraerlo y
/// no se deja seguir.
/// </summary>
public static class RevisionVersionService
{
    // =========================================================
    // ABIERTO DESDE EL ZIP / CARPETA TEMPORAL
    // =========================================================

    /// <summary>
    /// Carpeta del .exe si es temporal (abierto desde el .zip o desde un
    /// programa de compresión); null si está bien instalado. Solo Windows.
    /// </summary>
    public static string? CarpetaTemporal()
    {
        if (!OperatingSystem.IsWindows())
            return null;

        var carpeta = AppContext.BaseDirectory;

        try
        {
            var temp = Path.GetFullPath(Path.GetTempPath());

            if (carpeta.StartsWith(temp, StringComparison.OrdinalIgnoreCase))
                return carpeta;
        }
        catch
        {
            // sin TEMP: se revisa por nombre
        }

        foreach (var marca in new[] { @"\Temp1_", @"\Rar$", @"\7zO", @".zip\", @"\Temporary Internet Files\", @"\INetCache\" })
        {
            if (carpeta.Contains(marca, StringComparison.OrdinalIgnoreCase))
                return carpeta;
        }

        return null;
    }

    public const string MensajeCarpetaTemporal =
        "El punto de venta se abrió desde adentro del archivo .zip (o de una carpeta temporal), " +
        "y así puede abrir una versión anterior.\n\n" +
        "Ciérralo, da clic derecho al .zip → «Extraer todo», y abre PuntoDeVenta.exe desde la carpeta extraída.";
}
