using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Retiros;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Retiros;

namespace NovaCoreESDM.Views.Retiros;

/// <summary>Retiro parcial de efectivo (F4) sobre cualquier pantalla.</summary>
public partial class RetiroEfectivoWindow : Window
{
    private readonly RetiroEfectivoViewModel _vm = new();
    private readonly TicketVentaService _tickets = new();
    private readonly TextBox _monto;
    private readonly TextBox _password;


    public RetiroEfectivoWindow()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = _vm;

        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _password = this.FindControl<TextBox>("PasswordTextBox")!;

        _vm.Imprimir = ImprimirAsync;

        // Enter en la contraseña = autorizar.
        _password.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.ConfirmarAsync();
            }
        };

        AddHandler(KeyDownEvent, Ventana_KeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        Opened += async (_, _) =>
        {
            Dispatcher.UIThread.Post(() => _monto.Focus());
            await _vm.CargarDisponibleAsync();
        };

        // No se cierra a media autorización.
        Closing += (_, e) =>
        {
            if (_vm.EstaCargando)
                e.Cancel = true;
        };
    }


    private async void Ventana_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close();
                break;

            case Key.F3 when _vm.SinResultado:
                e.Handled = true;
                _vm.AlternarCalculadoraCommand.Execute(null);
                break;

            case Key.F10:
                e.Handled = true;
                await _vm.ConfirmarAsync();
                break;

            case Key.Enter when _vm.HayResultado:
                e.Handled = true;
                Close();
                break;
        }
    }


    private async Task<bool> ImprimirAsync(RetiroRegistrado retiro)
    {
        try
        {
            return await _tickets.ImprimirRetiroAsync(retiro);
        }
        catch (System.Exception ex)
        {
            System.Console.WriteLine($"RETIRO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}");
            return false;
        }
    }


    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close();
}
