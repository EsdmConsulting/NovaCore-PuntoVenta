using System;

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

using NovaCoreESDM.Controls;
using NovaCoreESDM.Views;

namespace NovaCoreESDM;

public partial class App
    : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(
            this);
    }


    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime
            is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Zoom automático para pantallas chicas (solo visual).
            AjustePantalla.Registrar();


            // Abierto desde adentro del .zip: puede ser una versión
            // anterior. Se avisa y se cierra (no se deja vender así).
            if (NovaCoreESDM.Services.Api.RevisionVersionService.CarpetaTemporal() is not null)
            {
                var aviso =
                    new NovaCoreESDM.Views.Comun.AvisoWindow(
                        "Extrae el punto de venta primero",
                        NovaCoreESDM.Services.Api.RevisionVersionService.MensajeCarpetaTemporal);

                aviso.Closed += (_, _) => desktop.Shutdown();

                desktop.MainWindow = aviso;
                aviso.Show();

                base.OnFrameworkInitializationCompleted();
                return;
            }


            var splashWindow =
                new SplashWindow();


            desktop.MainWindow =
                splashWindow;


            splashWindow.Show();


            // Registro de bloqueos de pantalla (diagnostico\bloqueos-*.log).
            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Iniciar();


            // Errores no atrapados: se anotan y la caja sigue vendiendo.
            RegistrarErroresGlobales();


            // Vigila el internet y envía solas las ventas hechas sin conexión.
            NovaCoreESDM.Services.Offline.VentasPendientesService.Iniciar();


            // Revisa si hay versión nueva del punto de venta (al abrir y cada
            // 2 horas), la descarga por detrás y la instala sola en el login.
            NovaCoreESDM.Views.Comun.InstaladorActualizacion.Escuchar();


            DispatcherTimer.RunOnce(
                () =>
                {
                    var loginWindow =
                        new LoginWindow();


                    desktop.MainWindow =
                        loginWindow;


                    loginWindow.Show();


                    splashWindow.Close();
                },
                TimeSpan.FromSeconds(
                    2));
        }


        base.OnFrameworkInitializationCompleted();
    }


    // =========================================================
    // ERRORES NO ATRAPADOS
    // =========================================================
    //
    // Antes una excepción en un evento de la pantalla cerraba el punto de
    // venta. Ahora se anota en diagnostico\bloqueos-*.log, se marca como
    // atendida y se muestra un aviso (sin bloquear, uno cada 30 s como máximo).
    // =========================================================

    private static DateTime _ultimoAvisoError = DateTime.MinValue;

    private static void RegistrarErroresGlobales()
    {
        Dispatcher.UIThread.UnhandledException += (_, e) =>
        {
            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.RegistrarError("ERROR en pantalla (atendido)", e.Exception);
            Console.WriteLine($"ERROR en pantalla (atendido): {e.Exception}");
            e.Handled = true;

            MostrarAvisoError(e.Exception);
        };

        System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.RegistrarError("Error en tarea sin esperar", e.Exception);
            e.SetObserved();
        };
    }

    private static void MostrarAvisoError(Exception ex)
    {
        if (DateTime.Now - _ultimoAvisoError < TimeSpan.FromSeconds(30))
            return;

        _ultimoAvisoError = DateTime.Now;

        try
        {
            new NovaCoreESDM.Views.Comun.AvisoWindow(
                    "Ocurrió un error",
                    "El punto de venta tuvo un error inesperado y lo registró. " +
                    "Puedes seguir trabajando; si se repite, avisa a sistemas.\n\n" +
                    ex.GetBaseException().Message)
                .Show();
        }
        catch
        {
            // Si ni el aviso se puede mostrar, basta con el registro.
        }
    }
}