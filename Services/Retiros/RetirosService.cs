using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Retiros;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Retiros;

/// <summary>Retiros parciales de efectivo (api/pos/retiros). Solo en línea: necesitan autorización.</summary>
public class RetirosService
{
    private const string SinConexion =
        "No hay conexión con el servidor. El retiro de efectivo necesita internet (lo autoriza el supervisor en línea).";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    public Task<RespuestaCobroTickets<EfectivoDisponible>> DisponibleAsync(int idTurno) =>
        EnviarAsync<EfectivoDisponible>(HttpMethod.Get, $"api/pos/retiros/disponible?id_turno={idTurno}", null, 15, "consultar el efectivo de la gaveta");

    public Task<RespuestaCobroTickets<RetiroRegistrado>> RegistrarAsync(RegistrarRetiroRequest request) =>
        EnviarAsync<RetiroRegistrado>(HttpMethod.Post, "api/pos/retiros", request, 30, "registrar el retiro");

    public Task<RespuestaCobroTickets<List<RetiroRegistrado>>> DelTurnoAsync(int idTurno) =>
        EnviarAsync<List<RetiroRegistrado>>(HttpMethod.Get, $"api/pos/retiros?id_turno={idTurno}", null, 15, "consultar los retiros del turno");


    private static async Task<RespuestaCobroTickets<T>> EnviarAsync<T>(
        HttpMethod metodo, string ruta, object? cuerpo, int segundos, string que)
    {
        if (!ConexionService.EstaEnLinea)
            return Fallo<T>(SinConexion);

        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(segundos));
            using var response = metodo == HttpMethod.Post
                ? await ApiClient.Http.PostAsJsonAsync(ruta, cuerpo, limite.Token)
                : await ApiClient.Http.GetAsync(ruta, limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            // No se escribe en consola la petición: lleva la contraseña del supervisor.
            Console.WriteLine($"RESPUESTA API RETIROS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene los retiros de efectivo."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(ex is OperationCanceledException && metodo == HttpMethod.Post
                ? "El servidor tardó en responder. NO repitas el retiro sin revisar: vuelve a presionar F10 (no se duplica) o revisa los retiros del turno."
                : SinConexion);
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
