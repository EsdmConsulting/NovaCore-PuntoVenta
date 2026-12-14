using System;
using System.IO;
using System.Text.Json;

namespace NovaCoreESDM.Services.Configuration;

/// <summary>
/// Perfil de teclado de este equipo (teclado.json):
///   • "NovaCore" (por defecto): las teclas de siempre.
///   • "SAN": el mapa de teclas del sistema anterior de Luis Fer
///     (especificación POS Web, sección 6), para que el personal
///     capacitado en SAN no tenga que reaprender.
/// Se guarda por equipo para no cambiarle las teclas a quien ya usa NovaCore.
/// </summary>
public static class TecladoConfigurationService
{
    public const string PerfilNovaCore = "NovaCore";
    public const string PerfilSan = "SAN";

    private static readonly string Archivo =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "teclado.json");

    private static readonly JsonSerializerOptions Opciones =
        new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static string? _perfil;

    /// <summary>Se dispara al cambiar el perfil desde Configuración.</summary>
    public static event Action? Cambio;


    public static string Perfil => _perfil ??= Leer();

    public static bool EsSan => string.Equals(Perfil, PerfilSan, StringComparison.OrdinalIgnoreCase);


    public static void Guardar(string perfil)
    {
        perfil = string.Equals(perfil, PerfilSan, StringComparison.OrdinalIgnoreCase)
            ? PerfilSan
            : PerfilNovaCore;

        Directory.CreateDirectory(PrinterConfigurationService.DirectorioDatos);
        File.WriteAllText(Archivo, JsonSerializer.Serialize(new Datos { Perfil = perfil }, Opciones));

        _perfil = perfil;
        Cambio?.Invoke();
    }


    private static string Leer()
    {
        try
        {
            if (File.Exists(Archivo))
            {
                var datos = JsonSerializer.Deserialize<Datos>(File.ReadAllText(Archivo), Opciones);

                if (string.Equals(datos?.Perfil, PerfilSan, StringComparison.OrdinalIgnoreCase))
                    return PerfilSan;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"teclado.json inválido, se usa el teclado NovaCore: {ex.Message}");
        }

        return PerfilNovaCore;
    }


    private sealed class Datos
    {
        public string Perfil { get; set; } = PerfilNovaCore;
    }
}
