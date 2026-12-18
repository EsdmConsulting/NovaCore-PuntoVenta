using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Retiros;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Retiros;

namespace NovaCoreESDM.Views.Retiros;

/// <summary>Retiro parcial de efectivo (F4) como pantalla; la venta en curso no se pierde.</summary>
public partial class RetiroEfectivoView : UserControl
{
    private readonly TicketVentaService _tickets = new();
    private RetiroEfectivoViewModel? _vm;
    private readonly TextBox _monto;
    private readonly TextBox _password;
    private readonly TextBox _folio;


    public RetiroEfectivoView()
    {
        AvaloniaXamlLoader.Load(this);

        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _password = this.FindControl<TextBox>("PasswordTextBox")!;
        _folio = this.FindControl<TextBox>("FolioReimprimirTextBox")!;

        _password.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                await _vm.ConfirmarAsync();
            }
        };

        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (_vm is null) return;

            // Enter en el folio busca el retiro a reimprimir (no regresa a vender).
            if (e.Key == Key.Enter && _folio.IsKeyboardFocusWithin)
            {
                e.Handled = true;
                await _vm.BuscarRetiroCommand.ExecuteAsync(null);
                return;
            }

            switch (e.Key)
            {
                case Key.Escape when !_vm.EstaCargando:
                    e.Handled = true;
                    _vm.VolverAVender?.Invoke();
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
                    _vm.VolverAVender?.Invoke();
                    break;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.Imprimir = null;
            _vm.EnfocarMonto = null;
        }

        _vm = DataContext as RetiroEfectivoViewModel;

        if (_vm is not null)
        {
            _vm.Imprimir = ImprimirAsync;
            _vm.EnfocarMonto = () => Dispatcher.UIThread.Post(() => { _monto.Focus(); _monto.SelectAll(); });
        }
    }


    private async Task<bool> ImprimirAsync(RetiroRegistrado retiro)
    {
        try { return await _tickets.ImprimirRetiroAsync(retiro); }
        catch (Exception ex) { Console.WriteLine($"RETIRO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }
}
