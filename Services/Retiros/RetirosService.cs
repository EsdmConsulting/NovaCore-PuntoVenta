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

    /// <summary>Un retiro por su id (también de turnos cerrados): para reimprimir sus vales.</summary>
    public Task<RespuestaCobroTickets<RetiroRegistrado>> DetalleAsync(int idRetiro) =>
        EnviarAsync<RetiroRegistrado>(HttpMethod.Get, $"api/pos/retiros/{idRetiro}", null, 15, "consultar el retiro");

    /// <summary>Código de la respuesta cuando el POST no recibió contestación: el retiro pudo quedar registrado.</summary>
    public const string SinRespuesta = "SIN_RESPUESTA";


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

            var leida = Leer<T>(contenido);

            // POST con respuesta ilegible (vacía o cortada): el servidor pudo guardar el retiro antes de fallar.
            if (leida is null && metodo == HttpMethod.Post && (int)response.StatusCode != 404)
            {
                var incierto = Fallo<T>($"El servidor respondió {(int)response.StatusCode} sin confirmar el retiro. " +
                                        "NO lo repitas con otro monto: presiona F10 otra vez (no se duplica) o revisa «Retiros del turno».");
                incierto.Codigo = SinRespuesta;
                return incierto;
            }

            return leida ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene los retiros de efectivo."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            // En un POST el servidor pudo guardar el retiro aunque la respuesta no llegara: se marca para reintentar
            // con el mismo uuid_operacion (el servidor contesta idempotente y no lo duplica).
            if (metodo == HttpMethod.Post)
            {
                var fallo = Fallo<T>(ex is OperationCanceledException
                    ? "El servidor tardó en responder. NO repitas el retiro con otro monto: presiona F10 otra vez (no se duplica) o revisa «Retiros del turno»."
                    : "Se perdió la conexión al registrar el retiro. Presiona F10 otra vez cuando regrese la conexión (no se duplica) o revisa «Retiros del turno».");
                fallo.Codigo = SinRespuesta;
                return fallo;
            }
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
