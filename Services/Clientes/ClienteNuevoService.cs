using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Clientes;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Clientes;

/// <summary>
/// Alta de cliente desde el POS (POST api/pos/clientes) y catálogos fiscales
/// (GET api/pos/clientes/catalogos-fiscales; si no existen, los del SAT).
/// </summary>
public class ClienteNuevoService
{
    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    private static CatalogosFiscales? _catalogos;


    public async Task<CatalogosFiscales> CatalogosAsync()
    {
        if (_catalogos is not null)
            return _catalogos;

        if (ConexionService.EstaEnLinea)
        {
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                using var response = await ApiClient.Http.GetAsync("api/pos/clientes/catalogos-fiscales", limite.Token);
                var contenido = await response.Content.ReadAsStringAsync(limite.Token);
                var leido = Leer<CatalogosFiscales>(contenido);

                if (leido is { Ok: true, Data: { } datos } && datos.Regimenes.Count > 0 && datos.Usos.Count > 0)
                    return _catalogos = datos;
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
            {
            }
        }

        // Sin la ruta en el servidor: catálogos del SAT (no se guardan en caché
        // para volver a intentar con los del servidor la siguiente vez).
        return CatalogosFiscales.Sat();
    }


    public async Task<RespuestaCobroTickets<ClientePos>> CrearAsync(NuevoClienteRequest request)
    {
        if (!ConexionService.EstaEnLinea)
            return Fallo("No hay conexión con el servidor. Para dar de alta un cliente se necesita internet.");

        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var response = await ApiClient.Http.PostAsJsonAsync("api/pos/clientes", request, limite.Token);
            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API ALTA CLIENTE ({(int)response.StatusCode}): {contenido}");

            return Leer<ClientePos>(contenido) ?? Fallo(
                (int)response.StatusCode is 404 or 405
                    ? "El servidor todavía no permite dar de alta clientes desde la caja."
                    : $"El servidor respondió {(int)response.StatusCode} al dar de alta el cliente.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo(ex is OperationCanceledException
                ? "El servidor tardó en responder. Presiona Enviar otra vez: el cliente no se duplica."
                : "No hay conexión con el servidor. Para dar de alta un cliente se necesita internet.");
        }
    }


    private static RespuestaCobroTickets<ClientePos> Fallo(string mensaje) => new() { Res = 0, Msg = mensaje };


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
