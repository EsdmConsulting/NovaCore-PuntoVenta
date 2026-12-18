using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Facturacion;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Facturacion;

/// <summary>Timbrado de la factura al cobrar (api/pos/ventas/{id}/factura...).</summary>
public class FacturacionPosService
{
    private const string SinConexion =
        "No hay conexión con el servidor. La venta quedó cobrada; la factura se puede timbrar después desde «Facturas pendientes».";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    public Task<RespuestaCobroTickets<PreparacionFactura>> PrepararAsync(int idVenta) =>
        EnviarAsync<PreparacionFactura>(HttpMethod.Get, $"api/pos/ventas/{idVenta}/factura/preparar", null, 20, "preparar la factura");


    /// <summary>El servidor espera al PAC ~20 s; damos margen antes de cortar.</summary>
    public Task<RespuestaCobroTickets<ResultadoFactura>> FacturarAsync(int idVenta, FacturarVentaRequest request) =>
        EnviarAsync<ResultadoFactura>(HttpMethod.Post, $"api/pos/ventas/{idVenta}/facturar", request, 45, "timbrar la factura");


    public Task<RespuestaCobroTickets<ResultadoFactura>> ConsultarAsync(int idVenta) =>
        EnviarAsync<ResultadoFactura>(HttpMethod.Get, $"api/pos/ventas/{idVenta}/factura", null, 45, "consultar la factura");


    public Task<RespuestaCobroTickets<List<FacturaPendiente>>> ObtenerPendientesAsync(int dias = 7) =>
        EnviarAsync<List<FacturaPendiente>>(HttpMethod.Get, $"api/pos/facturas/pendientes?id_caja={PosSession.IdCaja}&dias={dias}", null, 20, "las facturas pendientes");


    /// <summary>
    /// PDF de la factura timbrada (GET api/pos/ventas/{id}/factura/pdf).
    /// Devuelve los bytes o el motivo por el que no se pudo.
    /// </summary>
    public async Task<(byte[]? Pdf, string? Error)> DescargarPdfAsync(int idVenta)
    {
        if (!ConexionService.EstaEnLinea)
            return (null, "No hay conexión con el servidor para descargar la factura.");

        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(45));
            using var response = await ApiClient.Http.GetAsync($"api/pos/ventas/{idVenta}/factura/pdf", limite.Token);
            var bytes = await response.Content.ReadAsByteArrayAsync(limite.Token);

            // Un PDF empieza con «%PDF»; si no, el servidor mandó un JSON con el motivo.
            if (bytes.Length > 4 && bytes[0] == '%' && bytes[1] == 'P' && bytes[2] == 'D' && bytes[3] == 'F')
                return (bytes, null);

            var texto = System.Text.Encoding.UTF8.GetString(bytes);
            Console.WriteLine($"RESPUESTA API FACTURA PDF ({(int)response.StatusCode}): {texto}");
            var leido = Leer<object>(texto);
            return (null, leido?.Msg ?? $"El servidor respondió {(int)response.StatusCode} al descargar la factura.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return (null, ex is OperationCanceledException
                ? "La descarga de la factura tardó demasiado. Intenta otra vez."
                : "No hay conexión con el servidor para descargar la factura.");
        }
    }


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
            Console.WriteLine($"RESPUESTA API FACTURA POS {metodo} {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene la facturación desde caja. La venta quedó cobrada; el cliente puede facturar en el portal."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(ex is OperationCanceledException
                ? "El timbrado tardó demasiado. La venta quedó cobrada; revisa la factura en «Facturas pendientes»."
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
