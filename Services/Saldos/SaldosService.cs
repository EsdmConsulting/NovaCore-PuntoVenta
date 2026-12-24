using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Saldos;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Saldos;

/// <summary>
/// Saldos de clientes (api/pos/saldos): buscar, estado, depositar y
/// devolver. Siempre con internet: el saldo no se puede usar ni mover
/// sin el servidor (así no se gasta dos veces).
/// </summary>
public class SaldosService
{
    private const string SinConexion =
        "No hay conexión con el servidor. Para mover saldos se necesita internet (así no se gasta ni se deposita doble).";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    /// <summary>Con texto: todos los clientes activos. Sin texto: los que tienen saldo.</summary>
    public Task<RespuestaCobroTickets<List<ClienteSaldo>>> BuscarClientesAsync(string texto) =>
        EnviarAsync<List<ClienteSaldo>>(HttpMethod.Get,
            string.IsNullOrWhiteSpace(texto) ? "api/pos/saldos/clientes" : $"api/pos/saldos/clientes?q={Uri.EscapeDataString(texto.Trim())}",
            null, 20, "buscar clientes");

    public Task<RespuestaCobroTickets<EstadoSaldoCliente>> EstadoAsync(int idCliente) =>
        EnviarAsync<EstadoSaldoCliente>(HttpMethod.Get, $"api/pos/saldos/clientes/{idCliente}", null, 20, "consultar el saldo");

    public Task<RespuestaCobroTickets<DepositoSaldo>> DepositarAsync(DepositarSaldoRequest request) =>
        EnviarAsync<DepositoSaldo>(HttpMethod.Post, "api/pos/saldos/depositos", request, 30, "registrar el depósito");

    public Task<RespuestaCobroTickets<List<DepositoSaldo>>> DepositosDelTurnoAsync(int idTurno) =>
        EnviarAsync<List<DepositoSaldo>>(HttpMethod.Get, $"api/pos/saldos/depositos?id_turno={idTurno}", null, 20, "consultar los depósitos del turno");

    public Task<RespuestaCobroTickets<DevolucionSaldo>> DevolverAsync(DevolverSaldoRequest request) =>
        EnviarAsync<DevolucionSaldo>(HttpMethod.Post, "api/pos/saldos/devoluciones", request, 30, "registrar la devolución");


    /// <summary>
    /// Código cuando el POST no recibió contestación: la operación pudo quedar
    /// registrada. Se reintenta con el mismo uuid_operacion (no se duplica).
    /// </summary>
    public const string SinRespuesta = "SIN_RESPUESTA";


    // =========================================================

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

            // El cuerpo de la devolución lleva la contraseña del supervisor: no se imprime.
            Console.WriteLine($"RESPUESTA API SALDOS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");

            var leida = Leer<T>(contenido);

            // POST con respuesta ilegible: el servidor pudo guardar antes de fallar.
            if (leida is null && metodo == HttpMethod.Post && (int)response.StatusCode != 404)
            {
                var incierto = Fallo<T>($"El servidor respondió {(int)response.StatusCode} sin confirmar al {que}. " +
                                        "Vuelve a intentarlo con el mismo monto (no se duplica) o revisa el historial del cliente.");
                incierto.Codigo = SinRespuesta;
                return incierto;
            }

            return leida ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el módulo de saldos."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            if (metodo == HttpMethod.Post)
            {
                var fallo = Fallo<T>(ex is OperationCanceledException
                    ? "El servidor tardó en responder. Vuelve a intentarlo con el mismo monto (no se duplica) o revisa el historial del cliente."
                    : "Se perdió la conexión. Vuelve a intentarlo con el mismo monto cuando regrese (no se duplica) o revisa el historial del cliente.");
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
