using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Abonos;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Abonos;

namespace NovaCoreESDM.Views.Abonos;

/// <summary>Abono a crédito (F7) como pantalla del menú. Todo con teclado.</summary>
public partial class AbonoCreditoView : UserControl
{
    private readonly TicketVentaService _tickets = new();
    private AbonoCreditoViewModel? _vm;

    private readonly TextBox _busqueda;
    private readonly ListBox _resultados;
    private readonly TextBox _monto;
    private readonly ListBox _documentos;


    public AbonoCreditoView()
    {
        AvaloniaXamlLoader.Load(this);

        _busqueda = this.FindControl<TextBox>("BusquedaTextBox")!;
        _resultados = this.FindControl<ListBox>("ResultadosListBox")!;
        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _documentos = this.FindControl<ListBox>("DocumentosListBox")!;

        _busqueda.KeyDown += async (_, e) =>
        {
            if (_vm is null) return;
            if (e.Key == Key.Down && _resultados.ItemCount > 0)
            {
                _resultados.SelectedIndex = Math.Max(0, _resultados.SelectedIndex);
                _resultados.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.AbrirClienteAsync(null);
            }
        };

        _resultados.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                await _vm.AbrirClienteAsync(null);
            }
        };
        _resultados.DoubleTapped += async (_, _) => { if (_vm is not null) await _vm.AbrirClienteAsync(null); };

        // Espacio en las notas: marcar/desmarcar (en túnel: la lista usa el Espacio).
        _documentos.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Space && _vm is not null)
            {
                e.Handled = true;
                _vm.AlternarDocumento(null);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        _monto.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                await _vm.ConfirmarAsync();
            }
        };

        AddHandler(KeyDownEvent, Pantalla_KeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.EnfocarMonto = null;
            _vm.EnfocarBusqueda = null;
            _vm.Imprimir = null;
            _vm.SolicitarConfirmacion = null;
            _vm.SolicitarRevisionTarjeta = null;
        }

        _vm = DataContext as AbonoCreditoViewModel;

        if (_vm is not null)
        {
            _vm.EnfocarMonto = () => Enfocar(_monto);
            _vm.EnfocarBusqueda = () => Enfocar(_busqueda);
            _vm.Imprimir = ImprimirAsync;
            _vm.SolicitarConfirmacion = ConfirmarAsync;
            _vm.SolicitarRevisionTarjeta = (importe, debito, referencia, cliente) =>
                NovaCoreESDM.Views.Ventas.ConfirmarTarjetaWindow.RevisarAsync(this, importe, debito, referencia, cliente);
        }
    }


    private async void Pantalla_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;

        switch (e.Key)
        {
            case Key.F2:
                e.Handled = true;
                _vm.CambiarClienteCommand.Execute(null);
                break;
            case Key.F3 when _vm.HayCliente:
                e.Handled = true;
                _vm.UsarFifoCommand.Execute(null);
                break;
            case Key.F4 when _vm.HayCliente:
                e.Handled = true;
                _vm.LiquidarTodoCommand.Execute(null);
                break;
            case Key.F5 when _vm.HayCliente:
                e.Handled = true;
                EnfocarNotas();
                break;
            case Key.F10:
                e.Handled = true;
                await _vm.ConfirmarAsync();
                break;
            case Key.Enter when _vm.HayResultado:
                e.Handled = true;
                _vm.NuevoAbonoCommand.Execute(null);
                break;
            case Key.Escape when _vm.HayCliente && !_vm.EstaCargando:
                e.Handled = true;
                _vm.CambiarClienteCommand.Execute(null);
                break;
        }
    }


    private void EnfocarNotas()
    {
        if (_documentos.ItemCount == 0) return;
        if (_documentos.SelectedIndex < 0) _documentos.SelectedIndex = 0;
        var indice = _documentos.SelectedIndex;
        _documentos.ScrollIntoView(indice);
        Dispatcher.UIThread.Post(() =>
        {
            if (_documentos.ContainerFromIndex(indice) is Control renglon)
                renglon.Focus(NavigationMethod.Directional);
            else
                _documentos.Focus();
        });
    }


    private async Task<bool> ConfirmarAsync(string cliente, string forma, decimal monto, decimal anterior, decimal nuevo, string notas, string? aviso)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return true;

        var ventana = new ConfirmarAbonoWindow(cliente, forma, monto, anterior, nuevo, notas, aviso);
        return await ventana.ShowDialog<bool>(owner);
    }


    private async Task<bool> ImprimirAsync(AbonoRegistrado abono)
    {
        try { return await _tickets.ImprimirAbonoAsync(abono); }
        catch (Exception ex) { Console.WriteLine($"ABONO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }


    private static void Enfocar(Control control) =>
        Dispatcher.UIThread.Post(() =>
        {
            control.Focus();
            if (control is TextBox caja) caja.SelectAll();
        });
}
