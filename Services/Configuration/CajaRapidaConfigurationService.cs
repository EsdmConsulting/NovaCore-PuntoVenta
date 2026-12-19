using System;
using System.IO;
using System.Text.Json;

namespace NovaCoreESDM.Services.Configuration;

/// <summary>
/// «Caja rápida» en este equipo (caja_rapida.json). Solo las cajas activadas
/// ven la opción en el menú: ahí se quitan productos sin motivo ni
/// contraseña, por eso se activa en Configuración con un administrador.
/// Se guarda por equipo, igual que la vista mostrador.
/// </summary>
public static class CajaRapidaConfigurationService
{
    private static readonly string Archivo =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "caja_rapida.json");

    private static readonly JsonSerializerOptions Opciones =
        new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    private static bool? _habilitada;

    /// <summary>Se dispara al activar o desactivar la Caja rápida.</summary>
    public static event Action? Cambio;


    public static bool Habilitada => _habilitada ??= Leer();


    public static void Guardar(bool habilitada)
    {
        Directory.CreateDirectory(PrinterConfigurationService.DirectorioDatos);
        File.WriteAllText(Archivo, JsonSerializer.Serialize(new Datos { Habilitada = habilitada }, Opciones));

        _habilitada = habilitada;
        Cambio?.Invoke();
    }


    private static bool Leer()
    {
        try
        {
            if (File.Exists(Archivo))
                return JsonSerializer.Deserialize<Datos>(File.ReadAllText(Archivo), Opciones)?.Habilitada ?? false;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"caja_rapida.json inválido, la Caja rápida queda apagada: {ex.Message}");
        }

        return false;
    }


    private sealed class Datos
    {
        public bool Habilitada { get; set; }
    }
}
