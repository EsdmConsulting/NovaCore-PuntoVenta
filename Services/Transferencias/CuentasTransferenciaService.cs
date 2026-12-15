using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Api;

namespace NovaCoreESDM.Services.Transferencias;

/// <summary>
/// Cuentas de la empresa para cobrar con transferencia (GET
/// api/pos/cuentas-transferencia). Si el servidor aún no la tiene o falla,
/// regresa una lista vacía y se cobra como antes (sin elegir cuenta).
/// </summary>
public static class CuentasTransferenciaService
{
    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    public static async Task<List<CuentaTransferencia>> ObtenerAsync()
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var response = await ApiClient.Http.GetAsync(
                $"api/pos/cuentas-transferencia?id_caja={PosSession.IdCaja}", limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API CUENTAS TRANSFERENCIA ({(int)response.StatusCode}): {contenido}");

            if (!response.IsSuccessStatusCode)
                return new List<CuentaTransferencia>();

            var inicio = contenido.IndexOf('{');
            if (inicio < 0)
                return new List<CuentaTransferencia>();

            var leido = JsonSerializer.Deserialize<RespuestaCobroTickets<CuentasTransferenciaData>>(
                contenido[inicio..], Opciones);

            return leido?.Data?.Cuentas ?? new List<CuentaTransferencia>();
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or JsonException)
        {
            Console.WriteLine($"No se pudieron leer las cuentas de transferencia: {ex.Message}");
            return new List<CuentaTransferencia>();
        }
    }
}
