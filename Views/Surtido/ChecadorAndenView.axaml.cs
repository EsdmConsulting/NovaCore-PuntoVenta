using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.ViewModels.Surtido;

namespace NovaCoreESDM.Views.Surtido;

public partial class ChecadorAndenView : UserControl
{
    /// <summary>La lista de «por entregar» se actualiza sola mientras la pantalla está abierta.</summary>
    private readonly DispatcherTimer _temporizador = new() { Interval = TimeSpan.FromSeconds(30) };

    private ChecadorAndenViewModel? _viewModel;
    private readonly TextBox _escaneo;


    public ChecadorAndenView()
    {
        AvaloniaXamlLoader.Load(this);

        _escaneo = this.FindControl<TextBox>("EscaneoTextBox")!;

        _temporizador.Tick += async (_, _) =>
        {
            if (_viewModel is not null)
                await _viewModel.CargarPendientesAsync();
        };

        _escaneo.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || _viewModel is null)
                return;

            e.Handled = true;
            _viewModel.EscanearCommand.Execute(null);
        };

        KeyDown += async (_, e) =>
        {
            if (_viewModel is null)
                return;

            if (e.Key == Key.F5)
            {
                e.Handled = true;
                await _viewModel.CargarPendientesAsync();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                _viewModel.LimpiarCommand.Execute(null);
            }
        };
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.Alertar = null;
            _viewModel.EnfocarEscaneo = null;
        }

        _viewModel = DataContext as ChecadorAndenViewModel;

        if (_viewModel is not null)
        {
            _viewModel.Alertar = Alertar;
            _viewModel.EnfocarEscaneo = Enfocar;
        }
    }


    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _temporizador.Start();
        Enfocar();
    }


    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _temporizador.Stop();
        base.OnDetachedFromVisualTree(e);
    }


    private void Enfocar() =>
        Dispatcher.UIThread.Post(() =>
        {
            _escaneo.Focus();
            _escaneo.SelectAll();
        });


    /// <summary>Tres pitidos para que el checador voltee a ver la pantalla.</summary>
    private static void Alertar()
    {
        if (!OperatingSystem.IsWindows())
            return;

        _ = Task.Run(() =>
        {
            try
            {
                for (var i = 0; i < 3; i++)
                    Console.Beep(1400, 220);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se pudo sonar la alerta: {ex.Message}");
            }
        });
    }
}
