using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using Avalonia.Threading;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Diagnostico;

/// <summary>
/// Registro de bloqueos de la pantalla (1.3.6).
///
/// Un hilo aparte le «toca la puerta» a la pantalla cada medio segundo. Si la
/// pantalla no contesta en 3 segundos (Windows la pondría en «No responde»),
/// anota en el equipo cuánto duró, qué fue lo último que se hizo, la memoria
/// y si había internet. Si el bloqueo pasa de 10 s se anota de una vez (por si
/// cierran el punto de venta a la fuerza) y se completa al terminar.
///
/// Archivo: &lt;datos&gt;\diagnostico\bloqueos-AAAA-MM-DD.log (se guardan 30 días).
/// También anota los errores que tumban la app.
/// </summary>
public static class MonitorBloqueos
{
    private static readonly TimeSpan Umbral = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan AvisoEnCurso = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan Intervalo = TimeSpan.FromMilliseconds(500);

    private static readonly object Candado = new();

    private static long _ultimoLatidoTicks = DateTime.UtcNow.Ticks;
    private static int _latidoPendiente;
    private static Thread? _hilo;

    private static string _ultimaAccion = "inicio";
    private static DateTime _ultimaAccionEn = DateTime.Now;

    public static string Carpeta { get; } =
        Path.Combine(PrinterConfigurationService.DirectorioDatos, "diagnostico");


    /// <summary>Arranca el monitor (una sola vez, al abrir la app).</summary>
    public static void Iniciar()
    {
        if (_hilo is not null)
            return;

        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Escribir($"ERROR que cerró la app | {Contexto()} | {e.ExceptionObject}");

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
            Escribir($"Error en segundo plano | {Contexto()} | {e.Exception.GetBaseException().Message}");

        _hilo = new Thread(Ciclo)
        {
            IsBackground = true,
            Name = "MonitorBloqueos",
            Priority = ThreadPriority.AboveNormal
        };
        _hilo.Start();

        LimpiarViejos();
        Escribir($"Inicio del punto de venta {VersionApp.Version} | {Contexto()}");
    }


    /// <summary>
    /// Anota un error que no tumbó la app (excepción de la pantalla o de una
    /// tarea en segundo plano que nadie esperó).
    /// </summary>
    public static void RegistrarError(string origen, Exception ex)
    {
        try
        {
            Escribir($"{origen} | {Contexto()} | {ex}");
        }
        catch
        {
            // El registro nunca debe provocar otro error.
        }
    }


    /// <summary>Lo último que hizo el punto de venta (se anota junto al bloqueo).</summary>
    public static void Marcar(string accion)
    {
        _ultimaAccion = accion;
        _ultimaAccionEn = DateTime.Now;
    }


    private static void Ciclo()
    {
        DateTime? inicioBloqueo = null;
        var accionAlBloquear = string.Empty;
        var anotadoEnCurso = false;

        while (true)
        {
            try
            {
                // Toca la puerta: si la pantalla está libre, contesta casi al instante.
                if (Interlocked.Exchange(ref _latidoPendiente, 1) == 0)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        Interlocked.Exchange(ref _ultimoLatidoTicks, DateTime.UtcNow.Ticks);
                        Interlocked.Exchange(ref _latidoPendiente, 0);
                    }, DispatcherPriority.Input);
                }

                Thread.Sleep(Intervalo);

                var sinContestar = DateTime.UtcNow - new DateTime(Interlocked.Read(ref _ultimoLatidoTicks), DateTimeKind.Utc);
                var trabada = sinContestar > Umbral && Volatile.Read(ref _latidoPendiente) == 1;

                if (trabada && inicioBloqueo is null)
                {
                    inicioBloqueo = DateTime.Now - sinContestar;
                    accionAlBloquear = $"{_ultimaAccion} (a las {_ultimaAccionEn:HH:mm:ss})";
                    anotadoEnCurso = false;
                }
                else if (trabada && !anotadoEnCurso && sinContestar > AvisoEnCurso)
                {
                    anotadoEnCurso = true;
                    Escribir($"PANTALLA TRABADA desde las {inicioBloqueo:HH:mm:ss} (sigue, van {sinContestar.TotalSeconds:N0} s) | última acción: {accionAlBloquear} | {Contexto()}");
                }
                else if (!trabada && inicioBloqueo is not null)
                {
                    var duracion = DateTime.Now - inicioBloqueo.Value;
                    Escribir($"PANTALLA TRABADA {duracion.TotalSeconds:N1} s (de {inicioBloqueo:HH:mm:ss} a {DateTime.Now:HH:mm:ss}) | última acción: {accionAlBloquear} | {Contexto()}");
                    inicioBloqueo = null;
                }
            }
            catch
            {
                // El monitor nunca debe tumbar el punto de venta.
                Thread.Sleep(Intervalo);
            }
        }
    }


    private static string Contexto()
    {
        try
        {
            using var proceso = Process.GetCurrentProcess();
            var memoriaMb = proceso.WorkingSet64 / 1048576;
            var privadaMb = proceso.PrivateMemorySize64 / 1048576;
            var gcMb = GC.GetTotalMemory(false) / 1048576;

            return $"memoria {memoriaMb:N0} MB (privada {privadaMb:N0} MB, .NET {gcMb:N0} MB, GC2 {GC.CollectionCount(2)})" +
                   $" | hilos {proceso.Threads.Count}" +
                   $" | internet {(ConexionService.EstaEnLinea ? "sí" : "no")}" +
                   $" | caja {(string.IsNullOrWhiteSpace(PosSession.CodigoCaja) ? "-" : PosSession.CodigoCaja)}" +
                   $"{(PosSession.CajaSoloVende ? " (solo vende)" : string.Empty)}" +
                   $" | v{VersionApp.Version}";
        }
        catch
        {
            return $"v{VersionApp.Version}";
        }
    }


    private static void Escribir(string linea)
    {
        try
        {
            lock (Candado)
            {
                Directory.CreateDirectory(Carpeta);
                File.AppendAllText(
                    Path.Combine(Carpeta, $"bloqueos-{DateTime.Now:yyyy-MM-dd}.log"),
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} | {linea}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // Sin disco no hay registro; el punto de venta sigue.
        }
    }


    private static void LimpiarViejos()
    {
        try
        {
            if (!Directory.Exists(Carpeta))
                return;

            foreach (var archivo in Directory.EnumerateFiles(Carpeta, "bloqueos-*.log")
                         .Where(f => File.GetLastWriteTime(f) < DateTime.Now.AddDays(-30)))
                File.Delete(archivo);
        }
        catch
        {
            // No importa.
        }
    }
}
