using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Abonos;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Abonos;

/// <summary>Abonos a crédito desde caja (api/pos/abonos). Necesita internet para no aplicar doble.</summary>
public class AbonosService
{
    private const string SinConexion =
        "No hay conexión con el servidor. Para recibir abonos a crédito se necesita internet (así no se aplica doble).";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    public Task<RespuestaCobroTickets<List<ClienteConAdeudo>>> BuscarClientesAsync(string texto) =>
        EnviarAsync<List<ClienteConAdeudo>>(HttpMethod.Get,
            string.IsNullOrWhiteSpace(texto) ? "api/pos/abonos/clientes" : $"api/pos/abonos/clientes?q={Uri.EscapeDataString(texto.Trim())}&todos=1",
            null, 20, "buscar clientes");

    public Task<RespuestaCobroTickets<EstadoCuentaCliente>> EstadoCuentaAsync(int idCliente) =>
        EnviarAsync<EstadoCuentaCliente>(HttpMethod.Get, $"api/pos/abonos/clientes/{idCliente}", null, 20, "consultar el estado de cuenta");

    /// <summary>El servidor puede timbrar el REP (~20 s): margen amplio.</summary>
    public Task<RespuestaCobroTickets<AbonoRegistrado>> RegistrarAsync(RegistrarAbonoRequest request) =>
        EnviarAsync<AbonoRegistrado>(HttpMethod.Post, "api/pos/abonos", request, 60, "registrar el abono");

    public Task<RespuestaCobroTickets<AbonoRegistrado>> ConsultarAsync(int idAbono) =>
        EnviarAsync<AbonoRegistrado>(HttpMethod.Get, $"api/pos/abonos/{idAbono}", null, 20, "consultar el abono");

    public Task<RespuestaCobroTickets<List<AbonoRegistrado>>> DelTurnoAsync(int idTurno) =>
        EnviarAsync<List<AbonoRegistrado>>(HttpMethod.Get, $"api/pos/abonos?id_turno={idTurno}", null, 20, "consultar los abonos del turno");

    public Task<RespuestaCobroTickets<RepAbono>> ConsultarRepAsync(int idAbono) =>
        EnviarAsync<RepAbono>(HttpMethod.Get, $"api/pos/abonos/{idAbono}/rep", null, 45, "consultar el complemento de pago");


    /// <summary>
    /// Código cuando el POST no recibió contestación (tiempo agotado, se cayó la
    /// conexión o respuesta ilegible): el abono pudo quedar registrado.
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
            Console.WriteLine($"RESPUESTA API ABONOS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");

            var leida = Leer<T>(contenido);

            // POST con respuesta ilegible: el servidor pudo guardar el abono antes de fallar.
            if (leida is null && metodo == HttpMethod.Post && (int)response.StatusCode != 404)
            {
                var incierto = Fallo<T>($"El servidor respondió {(int)response.StatusCode} sin confirmar el abono. " +
                                        "Revisa en «Abonos del turno» si quedó registrado; si vuelves a confirmar con el mismo monto y forma de pago, el servidor no lo cobra dos veces.");
                incierto.Codigo = SinRespuesta;
                return incierto;
            }

            return leida ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene los abonos desde caja."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            if (metodo == HttpMethod.Post)
            {
                var fallo = Fallo<T>(ex is OperationCanceledException
                    ? "El servidor tardó en responder. Revisa en «Abonos del turno» si quedó registrado; si vuelves a confirmar con el mismo monto y forma de pago, el servidor no lo cobra dos veces."
                    : "Se perdió la conexión al registrar el abono. Cuando regrese, confirma otra vez con el mismo monto y forma de pago (no se cobra dos veces) o revisa «Abonos del turno».");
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
