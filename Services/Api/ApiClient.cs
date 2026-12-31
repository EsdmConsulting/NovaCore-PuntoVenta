using System;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Api;

public static class ApiClient
{
    private static readonly CookieContainer CookieContainer = new();

    private static readonly HttpClientHandler Handler = new()
    {
        CookieContainer = CookieContainer,
        UseCookies = true,

        // Respuestas comprimidas (el catálogo baja de 3 MB a ~200 KB).
        AutomaticDecompression = DecompressionMethods.All
    };

    public static HttpClient Http { get; } = new(new ReconexionSesionHandler { InnerHandler = Handler })
    {
        // Pruebas o producción: se elige al compilar (ver AmbienteServidor).
        BaseAddress = new Uri(
            AmbienteServidor.Url),

        // Antes 100 s (valor por defecto): con un internet "a medias" el
        // cajero se quedaba esperando. A los 30 s se pasa a modo sin conexión.
        Timeout = TimeSpan.FromSeconds(30)
    };
}


/// <summary>
/// Si la sesión del servidor venció a media jornada (401), vuelve a entrar en
/// silencio con el usuario que ya tenía la caja abierta y repite la petición
/// una sola vez. Un 401 llega antes de que el servidor haga algo, así que
/// repetir no duplica nada. Sin credenciales en memoria (nadie ha entrado),
/// o si el login falla, se devuelve el 401 original y la pantalla avisa como antes.
/// </summary>
internal sealed class ReconexionSesionHandler : DelegatingHandler
{
    private static readonly SemaphoreSlim Entrando = new(1, 1);

    /// <summary>Cuándo se volvió a entrar por última vez (para no repetir el login por cada petición en paralelo).</summary>
    private static DateTime _ultimoLogin = DateTime.MinValue;

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var ruta = request.RequestUri?.ToString() ?? string.Empty;
        var reintentable = !ruta.Contains("api/pos/auth/", StringComparison.OrdinalIgnoreCase);

        // El cuerpo se guarda en memoria para poder mandarlo otra vez.
        if (reintentable && request.Content is not null)
            await request.Content.LoadIntoBufferAsync().ConfigureAwait(false);

        var inicio = DateTime.UtcNow;
        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (!reintentable || response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        var (usuario, contrasena) = SesionLocal.CredencialesEnMemoria;
        if (string.IsNullOrEmpty(usuario) || string.IsNullOrEmpty(contrasena))
            return response;

        if (!await VolverAEntrarAsync(usuario, contrasena, inicio).ConfigureAwait(false))
            return response;

        Console.WriteLine($"SESIÓN RENOVADA: se repite {request.Method} {ruta}");

        var repetida = Copiar(request);
        response.Dispose();
        return await base.SendAsync(repetida, cancellationToken).ConfigureAwait(false);
    }


    private static async Task<bool> VolverAEntrarAsync(string usuario, string contrasena, DateTime inicioPeticion)
    {
        await Entrando.WaitAsync().ConfigureAwait(false);
        try
        {
            // Otra petición ya volvió a entrar mientras esta esperaba: basta con repetir.
            if (_ultimoLogin > inicioPeticion)
                return true;

            var login = await new NovaCoreESDM.Services.Auth.AuthService().LoginAsync(usuario, contrasena).ConfigureAwait(false);
            if (login.Res != 1)
                return false;

            _ultimoLogin = DateTime.UtcNow;
            return true;
        }
        catch
        {
            return false;
        }
        finally
        {
            Entrando.Release();
        }
    }


    private static HttpRequestMessage Copiar(HttpRequestMessage original)
    {
        var copia = new HttpRequestMessage(original.Method, original.RequestUri)
        {
            Content = original.Content,
            Version = original.Version
        };

        foreach (var h in original.Headers)
            copia.Headers.TryAddWithoutValidation(h.Key, h.Value);

        foreach (var o in original.Options)
            ((System.Collections.Generic.IDictionary<string, object?>)copia.Options)[o.Key] = o.Value;

        return copia;
    }
}
