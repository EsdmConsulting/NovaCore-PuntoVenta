using System;
using System.IO;
using System.Text.Json;

namespace NovaCoreESDM.Services.Configuration;

/// <summary>
/// Vista de la pantalla de venta en este equipo (vista_venta.json).
///   • Normal (por defecto): catálogo a la izquierda y el ticket en tarjetas.
///   • Mostrador: el ticket ocupa la pantalla como una tabla grande y de alto
///     contraste, pensada para el monitor acostado bajo el vidrio del
///     mostrador y para trabajar todo con el teclado.
/// Se guarda por equipo, igual que el teclado.
/// </summary>
public static class VistaVentaConfigurationService
{
    private static readonly string Archivo =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "vista_venta.json");

    private static readonly JsonSerializerOptions Opciones =
        new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static bool? _mostrador;

    /// <summary>Se dispara al cambiar la vista (Configuración o el botón de la venta).</summary>
    public static event Action? Cambio;


    public static bool EsMostrador => _mostrador ??= Leer();


    public static void Guardar(bool mostrador)
    {
        Directory.CreateDirectory(PrinterConfigurationService.DirectorioDatos);
        File.WriteAllText(Archivo, JsonSerializer.Serialize(new Datos { Mostrador = mostrador }, Opciones));

        _mostrador = mostrador;
        Cambio?.Invoke();
    }


    private static bool Leer()
    {
        try
        {
            if (File.Exists(Archivo))
                return JsonSerializer.Deserialize<Datos>(File.ReadAllText(Archivo), Opciones)?.Mostrador ?? false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"vista_venta.json inválido, se usa la vista normal: {ex.Message}");
        }

        return false;
    }


    private sealed class Datos
    {
        public bool Mostrador { get; set; }
    }
}
