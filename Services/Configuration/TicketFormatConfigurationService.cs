using System;
using System.IO;
using System.Text.Json;
using NovaCoreESDM.Models.Configuration;

namespace NovaCoreESDM.Services.Configuration;

/// <summary>
/// Carga el formato del ticket desde ticket-format.json.
/// Si el archivo no existe, lo crea con los valores por defecto para
/// que se pueda editar a mano.
/// </summary>
public class TicketFormatConfigurationService
{
    private static readonly string ArchivoFormato =
        Path.Combine(
            PrinterConfigurationService.DirectorioDatos,
            "ticket-format.json");

    private static readonly JsonSerializerOptions Opciones =
        new()
        {
            WriteIndented = true,
            PropertyNameCaseInsensitive = true
        };


    public string ObtenerRuta() => ArchivoFormato;


    public TicketFormatConfiguration Obtener()
    {
        try
        {
            if (File.Exists(ArchivoFormato))
            {
                var json = File.ReadAllText(ArchivoFormato);

                var formato =
                    JsonSerializer.Deserialize<TicketFormatConfiguration>(
                        json,
                        Opciones);

                if (formato is not null)
                    return Normalizar(formato);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"ticket-format.json inválido, se usa el formato por defecto: {ex.Message}");

            // No se sobrescribe: así el usuario puede corregir su archivo.
            return new TicketFormatConfiguration();
        }

        // No existía: lo creamos con los valores por defecto.
        var porDefecto = new TicketFormatConfiguration();

        try
        {
            Directory.CreateDirectory(
                PrinterConfigurationService.DirectorioDatos);

            File.WriteAllText(
                ArchivoFormato,
                JsonSerializer.Serialize(porDefecto, Opciones));
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"No fue posible crear ticket-format.json: {ex.Message}");
        }

        return porDefecto;
    }


    /// <summary>Guarda el formato (p. ej. el ancho de papel elegido en Configuración).</summary>
    public void Guardar(TicketFormatConfiguration formato)
    {
        Directory.CreateDirectory(PrinterConfigurationService.DirectorioDatos);

        File.WriteAllText(
            ArchivoFormato,
            JsonSerializer.Serialize(Normalizar(formato), Opciones));
    }


    // Protege la impresión de valores absurdos escritos a mano.
    private static TicketFormatConfiguration Normalizar(
        TicketFormatConfiguration formato)
    {
        formato.AnchoCaracteres =
            Math.Clamp(formato.AnchoCaracteres, 24, 64);

        formato.Encabezado ??= new();

        // Los ticket-format.json ya guardados traen "GRUPO LUISFER" / "ESDM"
        // del formato anterior: se ignoran para que salga la unidad operativa.
        formato.Encabezado.RemoveAll(l =>
            string.Equals(l?.Trim(), "GRUPO LUISFER", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(l?.Trim(), "ESDM", StringComparison.OrdinalIgnoreCase));

        formato.Pie ??= new();
        formato.PoliticasCambio ??= new();

        // Texto provisional de política (POS e02bda3) que nadie definió: SAN
        // no imprime política y cierra con «REGRESE PRONTO». Si el archivo
        // conserva justo ese provisional, se cambia por el cierre de SAN.
        if (formato.PoliticasCambio.Count == 2 &&
            formato.PoliticasCambio[0] == "Para cambios o devoluciones es" &&
            formato.PoliticasCambio[1] == "indispensable presentar este ticket.")
        {
            formato.PoliticasCambio.Clear();

            if (formato.Pie.Count == 0)
                formato.Pie.Add("REGRESE PRONTO");
        }
        formato.MensajeFinal ??= string.Empty;
        formato.TextoQr ??= string.Empty;
        formato.TextoAvisoQr ??= new TicketFormatConfiguration().TextoAvisoQr;

        // El texto anterior del QR hablaba de "Plataforma LuisFer": ahora
        // el QR lleva directo al portal de facturación.
        if (string.Equals(formato.TextoQr.Trim(), "Escanea para ingresar a Plataforma LuisFer y Facturar", StringComparison.OrdinalIgnoreCase))
            formato.TextoQr = new TicketFormatConfiguration().TextoQr;

        return formato;
    }
}
