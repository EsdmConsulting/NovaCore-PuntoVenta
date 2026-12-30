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
using NovaCoreESDM.Models.Transferencias;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Transferencias;

/// <summary>Transferencias entre bodegas (api/pos/transferencias). Solo en línea.</summary>
public class TransferenciasService
{
    private const string SinConexion =
        "No hay conexión con el servidor. Las transferencias entre bodegas necesitan internet.";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static int Caja => PosSession.IdCaja;


    public Task<RespuestaCobroTickets<ContextoTransferencias>> ContextoAsync() =>
        Enviar<ContextoTransferencias>(HttpMethod.Get, $"api/pos/transferencias/contexto?id_caja={Caja}", null, "consultar las bodegas");

    public Task<RespuestaCobroTickets<List<ProductoTransferible>>> BuscarProductosAsync(string texto) =>
        Enviar<List<ProductoTransferible>>(HttpMethod.Get, $"api/pos/transferencias/productos?id_caja={Caja}&q={Uri.EscapeDataString(texto.Trim())}", null, "buscar productos");

    public Task<RespuestaCobroTickets<Transferencia>> EnviarAsync(EnviarTransferenciaRequest request) =>
        Enviar<Transferencia>(HttpMethod.Post, "api/pos/transferencias", request, "registrar la transferencia", 40);

    public Task<RespuestaCobroTickets<TransferenciasDelDia>> DelDiaAsync(DateTime? fecha = null) =>
        Enviar<TransferenciasDelDia>(HttpMethod.Get,
            $"api/pos/transferencias/dia?id_caja={Caja}" + (fecha is { } f ? $"&fecha={f:yyyy-MM-dd}" : string.Empty),
            null, "consultar las transferencias del día");

    public Task<RespuestaCobroTickets<Transferencia>> ConsultarAsync(string idOFolio) =>
        Enviar<Transferencia>(HttpMethod.Get, $"api/pos/transferencias/{Uri.EscapeDataString(idOFolio.Trim())}?id_caja={NovaCoreESDM.Models.Session.PosSession.IdCaja}", null, "consultar la transferencia");

    public Task<RespuestaCobroTickets<Transferencia>> RecibirAsync(int id, RecibirTransferenciaRequest request) =>
        Enviar<Transferencia>(HttpMethod.Post, $"api/pos/transferencias/{id}/recibir", request, "registrar la recepción");

    public Task<RespuestaCobroTickets<CierreTransferencias>> CerrarDiaAsync(CerrarDiaRequest request) =>
        Enviar<CierreTransferencias>(HttpMethod.Post, "api/pos/transferencias/cerrar-dia", request, "cerrar el día", 40);

    public Task<RespuestaCobroTickets<CierreTransferencias>> ConsultarCierreAsync(string folio) =>
        Enviar<CierreTransferencias>(HttpMethod.Get, $"api/pos/transferencias/cierres/{Uri.EscapeDataString(folio)}", null, "consultar el cierre");



    private static async Task<RespuestaCobroTickets<T>> Enviar<T>(HttpMethod metodo, string ruta, object? cuerpo, string que, int segundos = 20)
    {
        if (!ConexionService.EstaEnLinea)
            return new() { Res = 0, Msg = SinConexion };   // no se mandó nada

        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(segundos));
            using var response = metodo == HttpMethod.Post
                ? await ApiClient.Http.PostAsJsonAsync(ruta, cuerpo, limite.Token)
                : await ApiClient.Http.GetAsync(ruta, limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API TRANSFERENCIAS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");
            UltimaRespuesta = contenido;

            var inicio = contenido.IndexOf('{');
            if (inicio >= 0)
            {
                try
                {
                    var r = JsonSerializer.Deserialize<RespuestaCobroTickets<T>>(contenido[inicio..], Opciones);
                    if (r is not null)
                    {
                        r.SinConfirmar = !r.Ok && (int)response.StatusCode >= 500;
                        return r;
                    }
                }
                catch (JsonException)
                {
                    // Un error con "data" de otra forma (p. ej. renglones sin existencia).
                    try
                    {
                        var e = JsonSerializer.Deserialize<RespuestaCobroTickets<object>>(contenido[inicio..], Opciones);
                        if (e is not null)
                            return new()
                            {
                                Res = e.Res,
                                Msg = e.Msg,
                                Codigo = e.Codigo,
                                SinConfirmar = e.Res == 1 || (int)response.StatusCode >= 500
                            };
                    }
                    catch (JsonException) { }
                }
            }

            return new()
            {
                Res = 0,
                SinConfirmar = (int)response.StatusCode != 404,
                Msg = (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene las transferencias entre bodegas."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}."
            };
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return new()
            {
                Res = 0,
                SinConfirmar = true,
                Msg = ex is OperationCanceledException && metodo == HttpMethod.Post
                    ? "El servidor tardó en responder. Vuelve a confirmar (no se duplica) o revisa el listado del día."
                    : SinConexion
            };
        }
    }


    /// <summary>Último cuerpo recibido (para leer los renglones sin existencia).</summary>
    public static string? UltimaRespuesta { get; private set; }


    public static List<RenglonSinExistencia> RenglonesSinExistencia()
    {
        var texto = UltimaRespuesta;
        var inicio = texto?.IndexOf('{') ?? -1;
        if (texto is null || inicio < 0)
            return new();

        try
        {
            var r = JsonSerializer.Deserialize<RespuestaCobroTickets<ErrorEnvio>>(texto[inicio..], Opciones);
            return r?.Data?.Renglones ?? new();
        }
        catch (JsonException)
        {
            return new();
        }
    }
}
