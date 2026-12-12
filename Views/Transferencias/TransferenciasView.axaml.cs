using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NovaCoreESDM.Models.Transferencias;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Transferencias;

namespace NovaCoreESDM.Views.Transferencias;

public partial class TransferenciasView : UserControl
{
    private readonly TicketVentaService _tickets = new();
    private TransferenciasViewModel? _vm;
    private readonly TextBox _buscar;
    private readonly TextBox _folio;
    private readonly ListBox _renglones;


    public TransferenciasView()
    {
        AvaloniaXamlLoader.Load(this);

        _buscar = this.FindControl<TextBox>("BuscarTextBox")!;
        _folio = this.FindControl<TextBox>("FolioTextBox")!;
        _renglones = this.FindControl<ListBox>("RenglonesListBox")!;
        var resultados = this.FindControl<ListBox>("ResultadosListBox")!;

        _buscar.KeyDown += async (_, e) =>
        {
            if (_vm is null) return;
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.AgregarDesdeBusquedaAsync();
            }
            else if (e.Key == Key.Down && resultados.ItemCount > 0)
            {
                e.Handled = true;
                resultados.Focus();
            }
        };

        resultados.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                _vm.AgregarProducto(_vm.ResultadoSeleccionado);
            }
        };
        resultados.DoubleTapped += (_, _) => _vm?.AgregarProducto(_vm.ResultadoSeleccionado);

        _folio.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                await _vm.BuscarFolioAsync(null);
            }
        };

        AddHandler(KeyDownEvent, async (_, e) =>
        {
            if (_vm is null) return;

            switch (e.Key)
            {
                case Key.F2:
                    e.Handled = true;
                    _vm.Pestana = 0;
                    Enfocar(_buscar);
                    break;
                case Key.F10:
                    e.Handled = true;
                    if (_vm.Pestana == 0) await _vm.EnviarAsync();
                    else if (_vm.Pestana == 1) await _vm.RecibirAsync();
                    break;
                case Key.F5:
                    e.Handled = true;
                    await _vm.CargarDiaAsync();
                    break;
                case Key.Enter when e.Source is TextBox caja && caja.DataContext is RenglonTransferencia:
                    // Enter en la cantidad: regresa al buscador para el siguiente producto.
                    e.Handled = true;
                    Enfocar(_buscar);
                    break;
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_vm is not null)
        {
            _vm.ImprimirTransferencia = null;
            _vm.ImprimirCierre = null;
            _vm.EnfocarBusqueda = null;
            _vm.EnfocarCantidad = null;
        }

        _vm = DataContext as TransferenciasViewModel;

        if (_vm is not null)
        {
            _vm.ImprimirTransferencia = ImprimirAsync;
            _vm.ImprimirCierre = ImprimirCierreAsync;
            _vm.EnfocarBusqueda = () => Enfocar(_buscar);
            _vm.EnfocarCantidad = EnfocarCantidad;
        }
    }


    private void EnfocarCantidad() =>
        Dispatcher.UIThread.Post(() =>
        {
            var indice = _renglones.SelectedIndex;
            if (indice < 0) return;
            _renglones.ScrollIntoView(indice);
            Dispatcher.UIThread.Post(() =>
            {
                if (_renglones.ContainerFromIndex(indice) is Control renglon &&
                    renglon.FindDescendantOfType<TextBox>() is { } caja)
                {
                    caja.Focus();
                    caja.SelectAll();
                }
            }, DispatcherPriority.Background);
        });


    private static void Enfocar(TextBox caja) =>
        Dispatcher.UIThread.Post(() => { caja.Focus(); caja.SelectAll(); });


    private async Task<bool> ImprimirAsync(Transferencia t)
    {
        try { return await _tickets.ImprimirTransferenciaAsync(t); }
        catch (Exception ex) { Console.WriteLine($"TRANSFERENCIA REGISTRADA, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }


    private async Task<bool> ImprimirCierreAsync(CierreTransferencias c)
    {
        try { return await _tickets.ImprimirCierreTransferenciasAsync(c); }
        catch (Exception ex) { Console.WriteLine($"CIERRE REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }
}
