using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Documentos;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Documentos;

/// <summary>
/// Cobro en caja de cotizaciones y remisiones (api/pos/documentos-por-cobrar).
/// Siempre con internet: los documentos se consultan en vivo y el servidor
/// genera la remisión y deja el cobro en el turno en una sola transacción.
/// </summary>
public class DocumentosCobroService
{
    private const string Base = "api/pos/documentos-por-cobrar";

    private const string SinConexion =
        "No hay conexión con el servidor. Las cotizaciones y remisiones se cobran solo con internet.";

    /// <summary>El POST no recibió contestación: se reintenta con el mismo uuid_operacion (no se duplica).</summary>
    public const string SinRespuesta = "SIN_RESPUESTA";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    public Task<RespuestaCobroTickets<ListaDocumentosPorCobrar>> ListarAsync(string? texto, int pagina = 1, int porPagina = 30)
    {
        var ruta = $"{Base}?pagina={pagina}&por_pagina={porPagina}";
        if (!string.IsNullOrWhiteSpace(texto))
            ruta += $"&q={Uri.EscapeDataString(texto.Trim())}";
        return EnviarAsync<ListaDocumentosPorCobrar>(HttpMethod.Get, ruta, null, 20, "buscar documentos");
    }

    public Task<RespuestaCobroTickets<DocumentoPorCobrar>> DetalleAsync(string tipo, int id) =>
        EnviarAsync<DocumentoPorCobrar>(HttpMethod.Get, $"{Base}/{tipo}/{id}", null, 20, "consultar el documento");

    public Task<RespuestaCobroTickets<CobroDocumento>> CobrarAsync(CobrarDocumentoRequest request) =>
        EnviarAsync<CobroDocumento>(HttpMethod.Post, $"{Base}/cobrar", request, 60, "cobrar el documento");

    public Task<RespuestaCobroTickets<ListaCobrosDocumento>> CobrosDelTurnoAsync(int idTurno) =>
        EnviarAsync<ListaCobrosDocumento>(HttpMethod.Get, $"{Base}/cobros?id_turno={idTurno}", null, 20, "consultar los cobros del turno");

    public Task<RespuestaCobroTickets<CobroDocumento>> CancelarAsync(int idCobro, CancelarCobroDocumentoRequest request) =>
        EnviarAsync<CobroDocumento>(HttpMethod.Post, $"{Base}/cobros/{idCobro}/cancelar", request, 45, "cancelar el cobro");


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

            // La cancelación lleva la contraseña del supervisor: solo se imprime la respuesta.
            Console.WriteLine($"RESPUESTA API DOCUMENTOS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");

            var leida = Leer<T>(contenido);

            if (leida is null && metodo == HttpMethod.Post && (int)response.StatusCode != 404)
            {
                var incierto = Fallo<T>($"El servidor respondió {(int)response.StatusCode} sin confirmar al {que}. " +
                                        "Vuelve a intentarlo (no se duplica) o revisa los cobros del turno.");
                incierto.Codigo = SinRespuesta;
                return incierto;
            }

            return leida ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el cobro de cotizaciones y remisiones."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            if (metodo == HttpMethod.Post)
            {
                var fallo = Fallo<T>(ex is OperationCanceledException
                    ? "El servidor tardó en responder. Vuelve a intentarlo (no se duplica) o revisa los cobros del turno."
                    : "Se perdió la conexión. Vuelve a intentarlo cuando regrese (no se duplica) o revisa los cobros del turno.");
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
