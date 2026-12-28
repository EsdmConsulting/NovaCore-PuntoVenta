using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.Services.Actualizacion;

/// <summary>
/// Actualización automática del punto de venta.
///
/// La versión vigente se publica en el ERP (SISTEMAS › Apps y manuales ›
/// Punto de venta), subiendo el mismo .zip que se manda a las cajas. Cada caja:
///
///  1. Pregunta al servidor al abrir y cada 2 horas (GET api/pos/actualizacion),
///     y de paso reporta su versión para que el ERP muestre qué caja va atrasada.
///  2. Si le toca otra versión, la descarga por detrás mientras se trabaja y
///     comprueba el sha256 que dio el servidor.
///  3. Revisa que el programa nuevo sea de su mismo servidor (que un .zip de
///     PRUEBAS nunca se instale en una caja de producción, ni al revés).
///  4. Se instala sola cuando está en la pantalla de inicio de sesión (nadie con
///     sesión, nunca en medio de una venta): cambia los archivos, se cierra y se
///     vuelve a abrir. Si algo falla al cambiarlos, deja los anteriores.
///
/// La caja, la impresora y las ventas sin conexión no se tocan: viven en la
/// carpeta de datos, no junto al .exe. Solo instala en Windows; en otro sistema
/// (desarrollo en Mac) revisa y descarga si se pide con NOVACORE_ACTUALIZACION=1.
/// </summary>
public static class ActualizacionService
{
    private static readonly TimeSpan PrimeraRevision = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan CadaCuanto = TimeSpan.FromHours(2);
    private static readonly TimeSpan EsperaDescarga = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan ConfirmarArranqueTras = TimeSpan.FromMinutes(5);

    private const string NombreExe = "PuntoDeVenta.exe";
    private const string ExtensionAnterior = ".anterior";
    private const string ExtensionNuevo = ".nuevo";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private static readonly SemaphoreSlim Candado = new(1, 1);

    private static bool _iniciado;
    private static bool _instalando;


    /// <summary>Carpeta de trabajo: ...\NovaCoreESDM[-Produccion]\actualizacion.</summary>
    public static string Carpeta { get; } =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "actualizacion");

    private static string ArchivoEstado => Path.Combine(Carpeta, "estado.json");
    private static string ArchivoBitacora => Path.Combine(Carpeta, "bitacora.log");

    /// <summary>Carpeta del programa que está corriendo (donde se cambian los archivos).</summary>
    private static string CarpetaPrograma => AppContext.BaseDirectory;


    /// <summary>Una versión quedó descargada y revisada: avisa para instalarla si se está en el login.</summary>
    public static event Action? ListaParaInstalar;


    // =========================================================
    // ESTADO LOCAL
    // =========================================================

    public sealed class EstadoLocal
    {
        /// <summary>Id (td_apps_versiones) de la última versión que se instaló sola.</summary>
        public int IdInstalado { get; set; }

        public string? VersionInstalada { get; set; }

        /// <summary>Versión descargada y revisada, lista para instalarse en el login.</summary>
        public VersionLista? Lista { get; set; }

        /// <summary>Se acaba de instalar: en la siguiente revisión se reporta INSTALADA.</summary>
        public bool ReportarInstalada { get; set; }

        /// <summary>
        /// Versión que se rechazó por su contenido (de otro servidor o sin el
        /// .exe): no se vuelve a descargar cada 2 horas, solo se reporta.
        /// </summary>
        public int IdRechazado { get; set; }

        public string? MotivoRechazo { get; set; }
    }

    /// <summary>El .zip llegó bien pero no sirve para esta caja (no se reintenta).</summary>
    private sealed class PaqueteInvalidoException(string mensaje) : Exception(mensaje);

    public sealed class VersionLista
    {
        public int Id { get; set; }
        public string Version { get; set; } = string.Empty;
        public string Sha256 { get; set; } = string.Empty;

        /// <summary>sha256 de cada archivo ya preparado (ruta relativa → sha), para revisarlos otra vez antes de instalar.</summary>
        public Dictionary<string, string>? Archivos { get; set; }

        /// <summary>Carpeta con PuntoDeVenta.exe ya extraída.</summary>
        public string Carpeta { get; set; } = string.Empty;
    }

    public sealed class RespuestaRevision
    {
        [JsonPropertyName("res")] public int Res { get; set; }
        [JsonPropertyName("data")] public VersionServidor? Data { get; set; }
    }

    public sealed class VersionServidor
    {
        [JsonPropertyName("actualizar")] public bool Actualizar { get; set; }
        [JsonPropertyName("id")] public int Id { get; set; }
        [JsonPropertyName("version")] public string? Version { get; set; }
        [JsonPropertyName("canal")] public string? Canal { get; set; }
        [JsonPropertyName("notas")] public string? Notas { get; set; }
        [JsonPropertyName("tamano")] public long Tamano { get; set; }
        [JsonPropertyName("sha256")] public string? Sha256 { get; set; }
        [JsonPropertyName("url")] public string? Url { get; set; }

        /// <summary>"exe" (un solo PuntoDeVenta.exe) o "zip". Servidores viejos no lo mandan.</summary>
        [JsonPropertyName("formato")] public string? Formato { get; set; }
    }


    public static EstadoLocal LeerEstado()
    {
        try
        {
            if (File.Exists(ArchivoEstado))
                return JsonSerializer.Deserialize<EstadoLocal>(File.ReadAllText(ArchivoEstado), Json) ?? new();
        }
        catch (Exception ex)
        {
            Bitacora($"No se pudo leer el estado: {ex.Message}");
        }

        return new();
    }

    private static void GuardarEstado(EstadoLocal estado)
    {
        Directory.CreateDirectory(Carpeta);
        var tmp = ArchivoEstado + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(estado, Json));
        File.Move(tmp, ArchivoEstado, overwrite: true);
    }

    /// <summary>Hay una versión descargada y revisada esperando el login.</summary>
    public static bool HayLista =>
        LeerEstado().Lista is { } l && File.Exists(Path.Combine(l.Carpeta, NombreExe));


    // =========================================================
    // ARRANQUE
    // =========================================================

    private static bool Habilitado =>
        OperatingSystem.IsWindows() ||
        Environment.GetEnvironmentVariable("NOVACORE_ACTUALIZACION") == "1";

    /// <summary>
    /// Se llama una vez al abrir: limpia lo que dejó la instalación anterior y
    /// empieza a revisar (a los 15 s y luego cada 2 horas).
    /// </summary>
    public static void Iniciar()
    {
        if (_iniciado || !Habilitado)
            return;

        // Abierto desde adentro del .zip: no se toca nada (ya se avisa y se cierra).
        if (RevisionVersionService.CarpetaTemporal() is not null)
            return;

        _iniciado = true;

        _ = Task.Run(async () =>
        {
            // Los ".anterior" (respaldo de la versión previa) NO se borran al
            // abrir: si la versión nueva truena al arrancar, siguen ahí para
            // regresar a mano. Se borran al confirmar que arrancó bien
            // (inicio de sesión con turno, o unos minutos funcionando).
            _ = Task.Run(async () =>
            {
                await Task.Delay(ConfirmarArranqueTras);
                ConfirmarArranque("lleva unos minutos funcionando");
            });

            await Task.Delay(PrimeraRevision);

            while (true)
            {
                try
                {
                    await RevisarAsync();
                }
                catch (Exception ex)
                {
                    Bitacora($"Error al revisar: {ex.Message}");
                }

                await Task.Delay(CadaCuanto);
            }
        });
    }


    // =========================================================
    // 1. REVISAR
    // =========================================================

    /// <summary>Pregunta qué versión le toca y, si es otra, la descarga y la deja lista.</summary>
    public static async Task RevisarAsync()
    {
        if (!await Candado.WaitAsync(0))
            return; // ya hay una revisión o descarga en curso

        try
        {
            var estado = LeerEstado();

            var estadoReporte = estado.ReportarInstalada ? "INSTALADA" : estado.Lista is not null ? "LISTA" : "AL_DIA";
            var info = await ConsultarAsync(estadoReporte, null, estado);

            if (info is null)
                return;

            if (estado.ReportarInstalada)
            {
                estado.ReportarInstalada = false;
                GuardarEstado(estado);
            }

            if (!info.Actualizar || info.Id <= 0 || info.Id == estado.IdInstalado)
            {
                // Lo que estaba descargado ya no es lo vigente (p. ej. la quitaron).
                if (estado.Lista is not null && estado.Lista.Id != info.Id)
                {
                    BorrarDescarga(estado.Lista.Id);
                    estado.Lista = null;
                    GuardarEstado(estado);
                }

                return;
            }

            if (estado.Lista?.Id == info.Id && HayLista)
            {
                ListaParaInstalar?.Invoke();
                return;
            }

            if (estado.IdRechazado == info.Id)
            {
                await ConsultarAsync("ERROR", estado.MotivoRechazo, estado);
                return;
            }

            if (OperatingSystem.IsWindows() && PuedeEscribir() is { } sinPermiso)
            {
                await ConsultarAsync("ERROR", sinPermiso, estado);
                return;
            }

            Bitacora($"Hay versión nueva: {info.Version} (id {info.Id}, {info.Canal}). Descargando…");
            await ConsultarAsync("DESCARGANDO", info.Version, estado);

            try
            {
                var lista = await DescargarYRevisarAsync(info);

                estado = LeerEstado();

                if (estado.Lista is not null && estado.Lista.Id != lista.Id)
                    BorrarDescarga(estado.Lista.Id);

                estado.Lista = lista;
                GuardarEstado(estado);

                Bitacora($"Versión {lista.Version} lista para instalar.");
                await ConsultarAsync("LISTA", lista.Version, estado);

                ListaParaInstalar?.Invoke();
            }
            catch (Exception ex)
            {
                BorrarDescarga(info.Id);
                Bitacora($"No se pudo preparar la versión {info.Version}: {ex.Message}");

                if (ex is PaqueteInvalidoException)
                {
                    estado = LeerEstado();
                    estado.IdRechazado = info.Id;
                    estado.MotivoRechazo = Recortar(ex.Message, 280);
                    GuardarEstado(estado);
                }

                await ConsultarAsync("ERROR", Recortar(ex.Message, 280), estado);
            }
        }
        finally
        {
            Candado.Release();
        }
    }


    private static async Task<VersionServidor?> ConsultarAsync(string estado, string? detalle, EstadoLocal local)
    {
        try
        {
            var idCaja = (await new TerminalConfigurationService().ObtenerConfiguracionAsync())?.IdCaja ?? 0;

            var url =
                "api/pos/actualizacion" +
                $"?id_caja={idCaja}" +
                $"&version={Uri.EscapeDataString(VersionApp.Version)}" +
                $"&instalado={local.IdInstalado}" +
                $"&estado={estado}" +
                $"&equipo={Uri.EscapeDataString(Recortar(Environment.MachineName, 120))}" +
                (string.IsNullOrWhiteSpace(detalle) ? string.Empty : $"&detalle={Uri.EscapeDataString(Recortar(detalle, 280))}");

            var r = await ApiClient.Http.GetAsync(url);

            if (!r.IsSuccessStatusCode)
                return null; // servidor sin el cambio (404) o caído: se reintenta en 2 horas

            var texto = await r.Content.ReadAsStringAsync();
            var inicio = texto.IndexOf('{');

            if (inicio < 0)
                return null;

            var datos = JsonSerializer.Deserialize<RespuestaRevision>(texto[inicio..], Json);

            return datos?.Res == 1 ? datos.Data : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            return null; // sin internet: se reintenta después
        }
    }


    // =========================================================
    // 2. DESCARGAR Y REVISAR
    // =========================================================

    private static async Task<VersionLista> DescargarYRevisarAsync(VersionServidor info)
    {
        if (string.IsNullOrWhiteSpace(info.Url) || string.IsNullOrWhiteSpace(info.Sha256))
            throw new InvalidOperationException("El servidor no mandó la dirección o el sha256 de la versión.");

        // Dirección completa: solo https (nunca bajar un .exe por http plano).
        if (Uri.TryCreate(info.Url.Trim(), UriKind.Absolute, out var absoluta) &&
            !string.Equals(absoluta.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            throw new PaqueteInvalidoException($"La dirección de la versión no es https ({absoluta.Scheme}); no se descarga.");
        }

        var carpeta = Path.Combine(Carpeta, info.Id.ToString());

        if (Directory.Exists(carpeta))
            Directory.Delete(carpeta, recursive: true);

        Directory.CreateDirectory(carpeta);

        var zip = Path.Combine(carpeta, "paquete.zip");
        var parcial = zip + ".descargando";

        // Cliente propio: la descarga (~50 MB) tarda más que los 30 s del ApiClient.
        using (var http = new HttpClient { BaseAddress = ApiClient.Http.BaseAddress ?? new Uri(AmbienteServidor.Url), Timeout = EsperaDescarga })
        using (var r = await http.GetAsync(info.Url, HttpCompletionOption.ResponseHeadersRead))
        {
            if (!r.IsSuccessStatusCode)
                throw new InvalidOperationException($"El servidor no entregó la versión (HTTP {(int)r.StatusCode}).");

            await using var origen = await r.Content.ReadAsStreamAsync();
            await using var destino = File.Create(parcial);
            await origen.CopyToAsync(destino);
        }

        var tamano = new FileInfo(parcial).Length;

        if (info.Tamano > 0 && tamano != info.Tamano)
            throw new InvalidOperationException($"La descarga llegó incompleta ({tamano} de {info.Tamano} bytes).");

        var sha = await Sha256Async(parcial);

        if (!string.Equals(sha, info.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La descarga llegó dañada (el sha256 no coincide).");

        var extraido = Path.Combine(carpeta, "extraido");

        if (EsExe(info.Formato, parcial))
        {
            // Un solo PuntoDeVenta.exe (desde la 1.0.5): no hay nada que descomprimir.
            Directory.CreateDirectory(extraido);
            File.Move(parcial, Path.Combine(extraido, NombreExe), overwrite: true);
        }
        else
        {
            File.Move(parcial, zip, overwrite: true);

            // ExtractToDirectory rechaza rutas que salgan de la carpeta (../).
            ZipFile.ExtractToDirectory(zip, extraido, overwriteFiles: true);
            File.Delete(zip);
        }

        var raiz = BuscarCarpetaConExe(extraido)
                   ?? throw new PaqueteInvalidoException($"El .zip no trae {NombreExe} (en la raíz o en una sola carpeta).");

        var exe = Path.Combine(raiz, NombreExe);

        // Que nunca se instale en esta caja un punto de venta de otro servidor.
        if (!ContieneTextoUtf16(exe, AmbienteServidor.Url))
        {
            throw new PaqueteInvalidoException(
                $"La versión publicada es de otro servidor (esta caja es de {AmbienteServidor.Nombre}). " +
                "Sube el .exe o .zip del ambiente correcto.");
        }

        return new VersionLista
        {
            Id = info.Id,
            Version = info.Version ?? string.Empty,
            Sha256 = sha,
            Carpeta = raiz,
            Archivos = await HuellasAsync(raiz)
        };
    }


    /// <summary>
    /// ¿La versión es un .exe? Manda data.formato; si no viene (servidor
    /// viejo), se ve la cabecera del archivo: «MZ» es un .exe y «PK» un .zip.
    /// </summary>
    private static bool EsExe(string? formato, string ruta)
    {
        if (string.Equals(formato?.Trim(), "exe", StringComparison.OrdinalIgnoreCase))
            return true;

        if (string.Equals(formato?.Trim(), "zip", StringComparison.OrdinalIgnoreCase))
            return false;

        using var fs = File.OpenRead(ruta);
        Span<byte> cabecera = stackalloc byte[2];

        return fs.Read(cabecera) == 2 && cabecera[0] == (byte)'M' && cabecera[1] == (byte)'Z';
    }


    /// <summary>La carpeta con PuntoDeVenta.exe: la raíz del .zip o su única subcarpeta.</summary>
    public static string? BuscarCarpetaConExe(string extraido)
    {
        if (File.Exists(Path.Combine(extraido, NombreExe)))
            return extraido;

        var sub = Directory.GetDirectories(extraido)
            .Where(d => File.Exists(Path.Combine(d, NombreExe)))
            .ToList();

        return sub.Count == 1 ? sub[0] : null;
    }


    /// <summary>¿El archivo trae el texto en UTF-16 (así guarda .NET sus cadenas)?</summary>
    public static bool ContieneTextoUtf16(string ruta, string texto)
    {
        var buscado = Encoding.Unicode.GetBytes(texto);
        var bufer = new byte[1 << 20];
        var traslape = buscado.Length - 1;
        var guardado = 0;

        using var fs = File.OpenRead(ruta);

        while (true)
        {
            var leidos = fs.Read(bufer, guardado, bufer.Length - guardado);

            if (leidos == 0)
                return false;

            var total = guardado + leidos;

            if (bufer.AsSpan(0, total).IndexOf(buscado) >= 0)
                return true;

            // Conserva el final por si el texto quedó partido entre dos lecturas.
            guardado = Math.Min(traslape, total);
            Buffer.BlockCopy(bufer, total - guardado, bufer, 0, guardado);
        }
    }


    private static async Task<string> Sha256Async(string ruta)
    {
        await using var fs = File.OpenRead(ruta);
        var hash = await SHA256.HashDataAsync(fs);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }


    /// <summary>sha256 de cada archivo de la carpeta preparada.</summary>
    private static async Task<Dictionary<string, string>> HuellasAsync(string carpeta)
    {
        var huellas = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var archivo in Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories))
            huellas[Path.GetRelativePath(carpeta, archivo)] = await Sha256Async(archivo);

        return huellas;
    }


    /// <summary>
    /// Justo antes de instalar: los archivos preparados siguen siendo los
    /// que se revisaron al descargar (nadie los cambió ni se dañaron en disco).
    /// </summary>
    private static async Task<string?> RevisarPreparadaAsync(VersionLista lista)
    {
        if (lista.Archivos is not { Count: > 0 } esperados)
            return "la versión preparada no trae la lista de sha256 (preparada por una versión anterior)";

        var actuales = await HuellasAsync(lista.Carpeta);

        if (actuales.Count != esperados.Count)
            return $"cambió el número de archivos ({actuales.Count} de {esperados.Count})";

        foreach (var (relativo, sha) in esperados)
        {
            if (!actuales.TryGetValue(relativo, out var actual) ||
                !string.Equals(actual, sha, StringComparison.OrdinalIgnoreCase))
                return $"el sha256 de {relativo} ya no coincide";
        }

        return null;
    }


    // =========================================================
    // 3. INSTALAR (solo en el inicio de sesión)
    // =========================================================

    /// <summary>
    /// Instala la versión lista si nadie tiene sesión. Devuelve false si no
    /// había nada que instalar o no se pudo (el punto de venta sigue igual).
    /// Si devuelve true, el programa nuevo ya se abrió: hay que cerrar este.
    /// <paramref name="avisar"/> recibe la versión antes de empezar (para
    /// mostrar "Actualizando…").
    /// </summary>
    public static async Task<bool> InstalarSiHayListaAsync(Func<string, Task>? avisar)
    {
        if (_instalando || !OperatingSystem.IsWindows())
            return false;

        if (PosSession.IdUsuario > 0)
            return false; // alguien entró: se instala en el siguiente login

        var estado = LeerEstado();
        var lista = estado.Lista;

        if (lista is null || !File.Exists(Path.Combine(lista.Carpeta, NombreExe)))
            return false;

        _instalando = true;

        try
        {
            if (avisar is not null)
                await avisar(lista.Version);

            if (PosSession.IdUsuario > 0)
            {
                _instalando = false;
                return false; // entró alguien mientras salía el aviso
            }

            var problema = await RevisarPreparadaAsync(lista);

            if (problema is not null)
            {
                _instalando = false;
                Bitacora($"No se instala la versión {lista.Version}: {problema}. Se descargará otra vez.");
                BorrarDescarga(lista.Id);
                estado.Lista = null;
                GuardarEstado(estado);
                return false;
            }

            var destino = CarpetaPrograma;
            await Task.Run(() => CambiarArchivos(lista.Carpeta, destino));

            estado.IdInstalado = lista.Id;
            estado.VersionInstalada = lista.Version;
            estado.Lista = null;
            estado.ReportarInstalada = true;
            GuardarEstado(estado);

            Bitacora($"Instalada la versión {lista.Version} (id {lista.Id}) en {destino}.");

            Process.Start(new ProcessStartInfo(Path.Combine(destino, NombreExe))
            {
                WorkingDirectory = destino,
                UseShellExecute = false,
                Arguments = "--actualizado"
            });

            return true;
        }
        catch (Exception ex)
        {
            _instalando = false;
            Bitacora($"No se pudo instalar la versión {lista.Version}: {ex}");

            // No se reintenta la misma descarga: se vuelve a bajar en la siguiente revisión.
            BorrarDescarga(lista.Id);
            estado.Lista = null;
            GuardarEstado(estado);

            _ = ConsultarAsync("ERROR", Recortar($"No se pudo instalar {lista.Version}: {ex.Message}", 280), estado);
            return false;
        }
    }


    /// <summary>
    /// Copia la versión nueva sobre la carpeta del programa. Windows deja
    /// renombrar el .exe y las .dll que están en uso (no borrarlos).
    ///
    /// 1. Se copia cada archivo nuevo junto al actual con nombre temporal
    ///    (".nuevo") y se fuerza a disco (Flush): si se va la luz a media
    ///    copia, el programa actual sigue intacto.
    /// 2. Ya copiados todos, solo se renombra: el actual a ".anterior" y el
    ///    ".nuevo" a su nombre (operaciones instantáneas).
    /// Si algo falla, se borran los ".nuevo", se regresan los anteriores y no
    /// se cambia nada.
    /// </summary>
    public static void CambiarArchivos(string origen, string destino)
    {
        var copiados = new List<(string Final, string Nuevo)>();
        var hechos = new List<(string Destino, string? Anterior)>();

        try
        {
            // 1. Copiar con nombre temporal y forzar a disco.
            foreach (var archivo in Directory.GetFiles(origen, "*", SearchOption.AllDirectories))
            {
                var relativo = Path.GetRelativePath(origen, archivo);
                var final = Path.Combine(destino, relativo);
                var nuevo = final + ExtensionNuevo;

                Directory.CreateDirectory(Path.GetDirectoryName(final)!);

                copiados.Add((final, nuevo));

                using (var lectura = new FileStream(archivo, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var escritura = new FileStream(nuevo, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    lectura.CopyTo(escritura);
                    escritura.Flush(flushToDisk: true);
                }
            }

            // 2. Cambiar nombres.
            foreach (var (final, nuevo) in copiados)
            {
                string? anterior = null;

                if (File.Exists(final))
                {
                    anterior = final + ExtensionAnterior;

                    if (File.Exists(anterior))
                    {
                        try
                        {
                            File.Delete(anterior);
                        }
                        catch
                        {
                            // El de la vez pasada sigue en uso: otro nombre.
                            anterior = $"{final}.{DateTime.Now:yyyyMMddHHmmss}{ExtensionAnterior}";
                        }
                    }

                    File.Move(final, anterior);
                }

                hechos.Add((final, anterior));
                File.Move(nuevo, final);
            }
        }
        catch
        {
            for (var i = hechos.Count - 1; i >= 0; i--)
            {
                var (final, anterior) = hechos[i];

                try
                {
                    if (anterior is not null && File.Exists(anterior))
                    {
                        if (File.Exists(final))
                            File.Delete(final);

                        File.Move(anterior, final);
                    }
                    else if (anterior is null && File.Exists(final))
                    {
                        // Archivo que no existía antes: se quita.
                        File.Delete(final);
                    }
                }
                catch (Exception ex)
                {
                    Bitacora($"No se pudo regresar {final}: {ex.Message}");
                }
            }

            foreach (var (_, nuevo) in copiados)
            {
                try
                {
                    if (File.Exists(nuevo))
                        File.Delete(nuevo);
                }
                catch
                {
                    // se intenta de nuevo en la siguiente instalación
                }
            }

            throw;
        }
    }


    private static int _arranqueConfirmado;

    /// <summary>
    /// La versión actual arrancó bien (inicio de sesión con turno o unos
    /// minutos funcionando): ya se pueden borrar los ".anterior" y las
    /// descargas viejas. Solo actúa la primera vez.
    /// </summary>
    public static void ConfirmarArranque(string motivo)
    {
        if (!_iniciado || Interlocked.Exchange(ref _arranqueConfirmado, 1) == 1)
            return;

        _ = Task.Run(async () =>
        {
            try
            {
                if (Directory.GetFiles(CarpetaPrograma, "*" + ExtensionAnterior, SearchOption.TopDirectoryOnly).Length > 0)
                    Bitacora($"Arranque confirmado ({motivo}): se borran los respaldos .anterior.");

                await LimpiarAnterioresAsync();
            }
            catch (Exception ex)
            {
                Bitacora($"No se pudieron limpiar los respaldos: {ex.Message}");
            }
        });
    }


    /// <summary>Al abrir la versión nueva: borra los ".anterior" y las descargas viejas.</summary>
    private static async Task LimpiarAnterioresAsync()
    {
        // El programa anterior tarda unos segundos en cerrarse del todo.
        for (var intento = 0; intento < 5; intento++)
        {
            var quedan = 0;

            try
            {
                // Solo junto al .exe (el paquete no trae subcarpetas; si el programa
                // está en el Escritorio no se recorre todo el Escritorio).
                foreach (var f in Directory.GetFiles(CarpetaPrograma, "*" + ExtensionAnterior, SearchOption.TopDirectoryOnly)
                             .Concat(Directory.GetFiles(CarpetaPrograma, "*" + ExtensionNuevo, SearchOption.TopDirectoryOnly)))
                {
                    try
                    {
                        File.Delete(f);
                    }
                    catch
                    {
                        quedan++;
                    }
                }
            }
            catch
            {
                return;
            }

            if (quedan == 0)
                break;

            await Task.Delay(TimeSpan.FromSeconds(3));
        }

        try
        {
            var lista = LeerEstado().Lista?.Id;

            if (!Directory.Exists(Carpeta))
                return;

            foreach (var d in Directory.GetDirectories(Carpeta))
            {
                if (int.TryParse(Path.GetFileName(d), out var id) && id != lista)
                    BorrarDescarga(id);
            }
        }
        catch
        {
            // limpieza opcional
        }
    }


    // =========================================================
    // APOYO
    // =========================================================

    /// <summary>null si se puede escribir junto al .exe; si no, el motivo.</summary>
    private static string? PuedeEscribir()
    {
        try
        {
            var prueba = Path.Combine(CarpetaPrograma, $".prueba-escritura-{Environment.ProcessId}");
            File.WriteAllText(prueba, "ok");
            File.Delete(prueba);
            return null;
        }
        catch (Exception ex)
        {
            return Recortar(
                $"Sin permiso para escribir en {CarpetaPrograma} ({ex.GetType().Name}). " +
                "Instala el punto de venta en una carpeta como C:\\PuntoDeVenta.", 280);
        }
    }

    private static void BorrarDescarga(int id)
    {
        try
        {
            var d = Path.Combine(Carpeta, id.ToString());

            if (Directory.Exists(d))
                Directory.Delete(d, recursive: true);
        }
        catch (Exception ex)
        {
            Bitacora($"No se pudo borrar la descarga {id}: {ex.Message}");
        }
    }

    private static string Recortar(string texto, int max) =>
        texto.Length <= max ? texto : texto[..max];

    private static readonly object CandadoBitacora = new();

    public static void Bitacora(string texto)
    {
        Console.WriteLine($"[actualizacion] {texto}");

        try
        {
            lock (CandadoBitacora)
            {
                Directory.CreateDirectory(Carpeta);

                if (File.Exists(ArchivoBitacora) && new FileInfo(ArchivoBitacora).Length > 256 * 1024)
                    File.Move(ArchivoBitacora, ArchivoBitacora + ".1", overwrite: true);

                File.AppendAllText(ArchivoBitacora, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} v{VersionApp.Version} {texto}{Environment.NewLine}");
            }
        }
        catch
        {
            // la bitácora es opcional
        }
    }
}
