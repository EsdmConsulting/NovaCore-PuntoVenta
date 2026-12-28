using Avalonia;
using System;
using System.Threading;
using NovaCoreESDM;

namespace POS.Desktop;

sealed class Program
{
    // Initialization code. Don't use any Avalonia, third-party APIs or any
    // SynchronizationContext-reliant code before AppMain is called: things aren't initialized
    // yet and stuff might break.


   /*  [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp()
        .StartWithClassicDesktopLifetime(args);
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
    #if DEBUG
            .WithDeveloperTools()
    #endif
            .WithInterFont()
            .LogToTrace(); */
    // =========================================================
    // UNA SOLA INSTANCIA POR AMBIENTE
    // =========================================================
    //
    // Doble clic en el icono abría dos puntos de venta que chocaban en los
    // folios de ventas sin conexión y en la actualización. El nombre lleva
    // la carpeta de datos del ambiente: pruebas y producción sí pueden
    // abrirse a la vez (no comparten datos).
    // =========================================================

    private static readonly string NombreMutex =
        $"Global\\NovaCoreESDM-PuntoDeVenta-{NovaCoreESDM.Services.Api.AmbienteServidor.CarpetaDatos}";

    // Tras actualizar, el programa nuevo se abre mientras el anterior
    // termina de cerrarse: espera su turno en vez de salir.
    private static readonly TimeSpan EsperaTrasActualizar = TimeSpan.FromSeconds(60);

    [STAThread]
    public static void Main(string[] args)
    {
        Mutex? instancia = null;
        var propia = false;

        try
        {
            instancia = new Mutex(initiallyOwned: false, NombreMutex);

            try
            {
                var espera = Array.Exists(args, a => a == "--actualizado")
                    ? EsperaTrasActualizar
                    : TimeSpan.Zero;

                propia = instancia.WaitOne(espera);
            }
            catch (AbandonedMutexException)
            {
                // La otra instancia se cerró a la fuerza: el turno es nuestro.
                propia = true;
            }

            if (!propia)
            {
                // Ya hay un punto de venta abierto: se sale sin hacer nada.
                Console.WriteLine("El punto de venta ya está abierto; se cierra esta instancia.");
                return;
            }
        }
        catch (Exception ex)
        {
            // Si el sistema no deja crear el candado, se abre como antes.
            Console.WriteLine($"No se pudo revisar si ya hay otra instancia abierta: {ex.Message}");
        }

        try
        {
            BuildAvaloniaApp()
                .StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            if (propia)
            {
                try { instancia?.ReleaseMutex(); }
                catch { /* ya liberado */ }
            }

            instancia?.Dispose();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}