using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Surtido;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Surtido;

/// <summary>Checador de andén (api/pos/surtido). Todo necesita internet.</summary>
public class SurtidoService
{
    private const string SinConexion =
        "No hay conexión con el servidor. El checador de andén necesita internet para evitar entregas dobles.";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    public Task<RespuestaCobroTickets<ConsultaSurtido>> ConsultarAsync(string codigo) =>
        GetAsync<ConsultaSurtido>(
            $"api/pos/surtido/{Uri.EscapeDataString(codigo.Trim())}",
            "la orden de surtido");


    public Task<RespuestaCobroTickets<ResultadoEntrega>> EntregarAsync(int idVenta, string? observaciones) =>
        PostAsync<ResultadoEntrega>(
            $"api/pos/surtido/{idVenta}/entregar",
            new EntregarSurtidoRequest
            {
                IdCaja = PosSession.IdCaja > 0 ? PosSession.IdCaja : null,
                Observaciones = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim()
            },
            "registrar la entrega");


    public Task<RespuestaCobroTickets<List<SurtidoPendiente>>> ObtenerPendientesAsync(int horas = 12) =>
        GetAsync<List<SurtidoPendiente>>(
            $"api/pos/surtido/pendientes?id_unidad_operativa={PosSession.IdUnidadOperativa}&horas={horas}",
            "los pedidos por entregar");


    // =========================================================

    private static async Task<RespuestaCobroTickets<T>> GetAsync<T>(string ruta, string que)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var response = await ApiClient.Http.GetAsync(ruta, limite.Token);
            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API SURTIDO GET {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el checador de andén."
                    : $"El servidor respondió {(int)response.StatusCode} al consultar {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(SinConexion);
        }
    }


    private static async Task<RespuestaCobroTickets<T>> PostAsync<T>(string ruta, object cuerpo, string que)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            using var response = await ApiClient.Http.PostAsJsonAsync(ruta, cuerpo, limite.Token);
            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API SURTIDO POST {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el checador de andén."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(SinConexion);
        }
    }


    private static RespuestaCobroTickets<T> Fallo<T>(string mensaje) => new() { Res = 0, Msg = mensaje };


    private static RespuestaCobroTickets<T>? Leer<T>(string contenido)
    {
        var inicio = contenido.IndexOf('{');
        if (inicio < 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize<RespuestaCobroTickets<T>>(contenido[inicio..], Opciones);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
