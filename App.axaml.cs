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
}