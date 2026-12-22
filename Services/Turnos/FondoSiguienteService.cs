using System;
using System.IO;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

using NovaCoreESDM.Models.Turno;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.Services.Turnos;

/// <summary>
/// Fondo del siguiente turno: la cajera que hace el corte lo deja escrito
/// y el siguiente turno de esa caja lo ve propuesto (y lo puede cambiar).
/// Se guarda en el servidor (historial) y una copia en el equipo.
/// </summary>
public class FondoSiguienteService
{
    private static readonly string Archivo =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "fondo-siguiente.json");

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        WriteIndented = true
    };


    /// <summary>Guarda en el equipo y lo manda al servidor. true si el servidor lo guardó.</summary>
    public async Task<bool> GuardarAsync(int idCaja, int idTurno, decimal monto, string? cajera)
    {
        var local = new FondoSiguienteLocal
        {
            IdCaja = idCaja,
            IdTurnoOrigen = idTurno,
            Monto = monto,
            Cajera = cajera,
            Fecha = DateTime.Now.ToString("dd/MM/yyyy HH:mm")
        };
        GuardarLocal(local);

        return await EnviarAsync(local);
    }


    /// <summary>Reenvía la copia del equipo si no llegó al servidor.</summary>
    public async Task ReenviarPendienteAsync()
    {
        var local = LeerLocal();
        if (local is { Enviado: false, IdTurnoOrigen: > 0 })
            await EnviarAsync(local);
    }


    private async Task<bool> EnviarAsync(FondoSiguienteLocal local)
    {
        try
        {
            var response = await ApiClient.Http.PostAsJsonAsync(
                $"api/pos/turnos/{local.IdTurnoOrigen}/fondo-siguiente",
                new FondoSiguienteRequest { Monto = local.Monto });

            var contenido = Limpiar(await response.Content.ReadAsStringAsync());
            Console.WriteLine($"FONDO SIGUIENTE: HTTP {(int)response.StatusCode} {contenido}");

            using var doc = JsonDocument.Parse(contenido);
            var raiz = doc.RootElement;
            var ok = raiz.TryGetProperty("res", out var res) && res.ToString() == "1";

            // Otro turno ya lo tomó: ya no tiene caso reenviarlo.
            if (!ok && raiz.TryGetProperty("codigo", out var codigo) && codigo.ToString() == "FONDO_YA_USADO")
            {
                local.Enviado = true;
                GuardarLocal(local);
            }

            if (ok)
            {
                local.Enviado = true;
                if (raiz.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object
                    && data.TryGetProperty("id_fondo", out var id) && int.TryParse(id.ToString(), out var idFondo))
                    local.IdFondo = idFondo;
                GuardarLocal(local);
            }

            return ok;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FONDO SIGUIENTE NO ENVIADO (queda en el equipo): {ex.Message}");
            return false;
        }
    }


    /// <summary>
    /// Fondo propuesto para abrir turno en la caja: primero el del servidor;
    /// si no responde, el que quedó en este equipo para esa caja.
    /// </summary>
    public async Task<FondoSugerido?> ObtenerSugeridoAsync(int idCaja)
    {
        try
        {
            var response = await ApiClient.Http.GetAsync($"api/pos/turnos/fondo-sugerido?id_caja={idCaja}");
            var contenido = Limpiar(await response.Content.ReadAsStringAsync());

            if (response.IsSuccessStatusCode && !string.IsNullOrWhiteSpace(contenido))
            {
                var r = JsonSerializer.Deserialize<FondoSugeridoResponse>(contenido, Json);
                // Si la copia del equipo aún no llegó al servidor, manda la del equipo.
                var pendiente = LeerLocal();
                if (r is { Res: 1 } && !(pendiente is { Enviado: false } && pendiente.IdCaja == idCaja))
                    return r.Data; // null = no hay fondo pendiente en el servidor
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FONDO SUGERIDO: sin respuesta del servidor ({ex.Message})");
        }

        // Servidor sin el endpoint o sin conexión: la copia del equipo.
        var local = LeerLocal();
        if (local is null || local.IdCaja != idCaja)
            return null;

        return new FondoSugerido
        {
            IdFondo = local.IdFondo,
            Monto = local.Monto,
            IdTurnoOrigen = local.IdTurnoOrigen,
            UsuarioNombre = local.Cajera,
            Fecha = local.Fecha
        };
    }


    /// <summary>Al abrir el turno, la copia del equipo ya se usó.</summary>
    public void MarcarUsado()
    {
        try
        {
            if (File.Exists(Archivo))
                File.Delete(Archivo);
        }
        catch { }
    }


    private static FondoSiguienteLocal? LeerLocal()
    {
        try
        {
            return File.Exists(Archivo)
                ? JsonSerializer.Deserialize<FondoSiguienteLocal>(File.ReadAllText(Archivo), Json)
                : null;
        }
        catch
        {
            return null;
        }
    }


    private static void GuardarLocal(FondoSiguienteLocal local)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Archivo)!);
            File.WriteAllText(Archivo, JsonSerializer.Serialize(local, Json));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"FONDO SIGUIENTE: no se pudo guardar en el equipo: {ex.Message}");
        }
    }


    private static string Limpiar(string contenido)
    {
        var i = contenido.IndexOf('{');
        return i > 0 ? contenido[i..] : contenido;
    }
}
