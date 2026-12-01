using System;
using System.Threading.Tasks;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

using NovaCoreESDM.Services.Actualizacion;

namespace NovaCoreESDM.Views.Comun;

/// <summary>
/// Instala la versión nueva del punto de venta desde la pantalla de inicio de
/// sesión (nadie trabajando): muestra "Actualizando…", cambia los archivos,
/// abre el programa nuevo y cierra este. Ver ActualizacionService.
/// </summary>
public static class InstaladorActualizacion
{
    private static bool _escuchando;

    /// <summary>Se llama una vez al abrir: cuando una versión quede lista, se instala si se está en el login.</summary>
    public static void Escuchar()
    {
        if (_escuchando)
            return;

        _escuchando = true;

        ActualizacionService.ListaParaInstalar += () =>
            Dispatcher.UIThread.Post(async () =>
            {
                if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: LoginWindow { IsVisible: true } login })
                    await IntentarAsync(login);
            });

        ActualizacionService.Iniciar();
    }


    /// <summary>Si hay una versión lista y nadie tiene sesión, la instala.</summary>
    public static async Task IntentarAsync(Window ventana)
    {
        try
        {
            if (!ActualizacionService.HayLista)
                return;

            Window? aviso = null;

            var instalada = await ActualizacionService.InstalarSiHayListaAsync(async version =>
            {
                aviso = CrearAviso(version);
                aviso.Show(ventana);

                // Que se alcance a ver antes de cambiar los archivos.
                await Task.Delay(TimeSpan.FromSeconds(2));
            });

            if (instalada &&
                Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
                return;
            }

            aviso?.Close();
        }
        catch (Exception ex)
        {
            ActualizacionService.Bitacora($"Error al instalar desde el login: {ex.Message}");
        }
    }


    private static Window CrearAviso(string version) =>
        new()
        {
            Title = "Actualizando el punto de venta",
            Width = 460,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            WindowDecorations = WindowDecorations.BorderOnly,
            Background = Brushes.White,
            Content = new StackPanel
            {
                Margin = new Thickness(28),
                Spacing = 12,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"Actualizando a la versión {version}",
                        FontSize = 18,
                        FontWeight = FontWeight.SemiBold,
                        Foreground = new SolidColorBrush(Color.Parse("#0F172A"))
                    },
                    new TextBlock
                    {
                        Text = "El punto de venta se cerrará y se abrirá solo en unos segundos. No lo apagues.",
                        TextWrapping = TextWrapping.Wrap,
                        Foreground = new SolidColorBrush(Color.Parse("#475569"))
                    },
                    new ProgressBar
                    {
                        IsIndeterminate = true,
                        Height = 6,
                        HorizontalAlignment = HorizontalAlignment.Stretch
                    }
                }
            }
        };
}
