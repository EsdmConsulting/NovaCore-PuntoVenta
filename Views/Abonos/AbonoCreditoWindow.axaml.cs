using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Abonos;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Abonos;

namespace NovaCoreESDM.Views.Abonos;

/// <summary>Abono a crédito (F7) desde cualquier caja. Todo con teclado.</summary>
public partial class AbonoCreditoWindow : Window
{
    private readonly AbonoCreditoViewModel _vm = new();
    private readonly TicketVentaService _tickets = new();

    private readonly TextBox _busqueda;
    private readonly ListBox _resultados;
    private readonly TextBox _monto;
    private readonly ListBox _documentos;


    public AbonoCreditoWindow()
    {
        AvaloniaXamlLoader.Load(this);
        DataContext = _vm;

        _busqueda = this.FindControl<TextBox>("BusquedaTextBox")!;
        _resultados = this.FindControl<ListBox>("ResultadosListBox")!;
        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _documentos = this.FindControl<ListBox>("DocumentosListBox")!;

        _vm.EnfocarMonto = () => Enfocar(_monto);
        _vm.EnfocarBusqueda = () => Enfocar(_busqueda);
        _vm.Imprimir = ImprimirAsync;

        // Búsqueda: ↓ baja a la lista, Enter abre al primero/seleccionado.
        _busqueda.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Down && _resultados.ItemCount > 0)
            {
                _resultados.SelectedIndex = System.Math.Max(0, _resultados.SelectedIndex);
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
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.AbrirClienteAsync(null);
            }
        };
        _resultados.DoubleTapped += async (_, _) => await _vm.AbrirClienteAsync(null);

        // Espacio en la lista de notas: marcar/desmarcar. Va en «túnel»
        // porque la lista usa el Espacio para su propia selección.
        _documentos.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Space)
            {
                e.Handled = true;
                _vm.AlternarDocumento(null);
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        _monto.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.ConfirmarAsync();
            }
        };

        // En «túnel»: las teclas de la ventana ganan aunque el foco esté en
        // una lista o un campo que use Enter para otra cosa.
        AddHandler(KeyDownEvent, Ventana_KeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Opened += (_, _) => Enfocar(_busqueda);
    }


    private async void Ventana_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                if (!_vm.EstaCargando)
                    Close();
                break;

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
        }
    }


    /// <summary>
    /// Lleva el teclado al renglón seleccionado de las notas (el ListBox
    /// solo recibe el foco a través de sus renglones).
    /// </summary>
    private void EnfocarNotas()
    {
        if (_documentos.ItemCount == 0)
            return;

        if (_documentos.SelectedIndex < 0)
            _documentos.SelectedIndex = 0;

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


    private async Task<bool> ImprimirAsync(AbonoRegistrado abono)
    {
        try
        {
            return await _tickets.ImprimirAbonoAsync(abono);
        }
        catch (System.Exception ex)
        {
            System.Console.WriteLine($"ABONO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}");
            return false;
        }
    }


    private static void Enfocar(Control control) =>
        Dispatcher.UIThread.Post(() =>
        {
            control.Focus();
            if (control is TextBox caja)
                caja.SelectAll();
        });
}
