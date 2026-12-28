using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Saldos;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Saldos;

namespace NovaCoreESDM.Views.Saldos;

/// <summary>Saldos de clientes (Ctrl+F7). Todo con teclado.</summary>
public partial class SaldosView : UserControl
{
    private readonly TicketVentaService _tickets = new();
    private SaldosViewModel? _vm;

    private readonly TextBox _busqueda;
    private readonly ListBox _resultados;
    private readonly ListBox _conSaldo;
    private readonly TextBox _monto;


    public SaldosView()
    {
        AvaloniaXamlLoader.Load(this);

        _busqueda = this.FindControl<TextBox>("BusquedaTextBox")!;
        _resultados = this.FindControl<ListBox>("ResultadosListBox")!;
        _conSaldo = this.FindControl<ListBox>("ConSaldoListBox")!;
        _monto = this.FindControl<TextBox>("MontoTextBox")!;

        // Desde la búsqueda: ↓ baja a la lista, Enter abre el primero.
        _busqueda.KeyDown += async (_, e) =>
        {
            if (_vm is null) return;

            var lista = _vm.Resultados.Count > 0 ? _resultados : _conSaldo;

            if (e.Key == Key.Down && lista.ItemCount > 0)
            {
                lista.SelectedIndex = Math.Max(0, lista.SelectedIndex);
                lista.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.AbrirClienteAsync(lista.SelectedItem as ClienteSaldo ?? (lista.ItemCount > 0 ? lista.Items[0] as ClienteSaldo : null));
            }
        };

        foreach (var lista in new[] { _resultados, _conSaldo })
        {
            var actual = lista;
            actual.KeyDown += async (_, e) =>
            {
                if (e.Key == Key.Enter && _vm is not null && actual.SelectedItem is ClienteSaldo c)
                {
                    e.Handled = true;
                    await _vm.AbrirClienteAsync(c);
                }
            };
            actual.DoubleTapped += async (_, _) =>
            {
                if (_vm is not null && actual.SelectedItem is ClienteSaldo c)
                    await _vm.AbrirClienteAsync(c);
            };
            // Un clic basta en la lista de «clientes con saldo».
            if (actual == _conSaldo)
                actual.Tapped += async (_, _) =>
                {
                    if (_vm is not null && actual.SelectedItem is ClienteSaldo c)
                        await _vm.AbrirClienteAsync(c);
                };
        }

        _monto.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null)
            {
                e.Handled = true;
                await _vm.DepositarAsync();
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
            _vm.SolicitarConfirmacion = null;
            _vm.SolicitarRevisionTarjeta = null;
            _vm.SolicitarDevolucion = null;
            _vm.ImprimirDeposito = null;
            _vm.ImprimirDevolucion = null;
        }

        _vm = DataContext as SaldosViewModel;

        if (_vm is not null)
        {
            _vm.EnfocarMonto = () => Enfocar(_monto);
            _vm.EnfocarBusqueda = () => Enfocar(_busqueda);
            _vm.SolicitarConfirmacion = ConfirmarAsync;
            _vm.SolicitarRevisionTarjeta = (importe, debito, referencia, cliente) =>
                NovaCoreESDM.Views.Ventas.ConfirmarTarjetaWindow.RevisarAsync(this, importe, debito, referencia, cliente);
            _vm.SolicitarDevolucion = DevolucionAsync;
            _vm.ImprimirDeposito = ImprimirDepositoAsync;
            _vm.ImprimirDevolucion = ImprimirDevolucionAsync;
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
            case Key.F6 when _vm.PuedeDevolver:
                e.Handled = true;
                await _vm.DevolverCommand.ExecuteAsync(null);
                break;
            case Key.F10:
                e.Handled = true;
                await _vm.DepositarAsync();
                break;
            case Key.Escape when _vm.HayCliente && !_vm.EstaCargando:
                e.Handled = true;
                _vm.CambiarClienteCommand.Execute(null);
                break;
        }
    }


    private async Task<bool> ConfirmarAsync(string titulo, string renglones, string? aviso)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return true;

        return await new ConfirmarSaldoWindow(titulo, renglones, aviso).ShowDialog<bool>(owner);
    }


    private async Task<DevolucionSaldo?> DevolucionAsync(
        string cliente, decimal saldo, Func<decimal, string, string, string, Task<string?>> registrar)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        // La devolución registrada la guarda el ViewModel (registrar).
        await new DevolverSaldoWindow(cliente, saldo, registrar).ShowDialog<bool>(owner);
        return null;
    }


    private async Task<bool> ImprimirDepositoAsync(DepositoSaldo d)
    {
        try { return await _tickets.ImprimirDepositoSaldoAsync(d); }
        catch (Exception ex) { Console.WriteLine($"DEPÓSITO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }


    private async Task<bool> ImprimirDevolucionAsync(DevolucionSaldo d)
    {
        try { return await _tickets.ImprimirDevolucionSaldoAsync(d); }
        catch (Exception ex) { Console.WriteLine($"DEVOLUCIÓN REGISTRADA, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }


    private static void Enfocar(Control control) =>
        Dispatcher.UIThread.Post(() =>
        {
            control.Focus();
            if (control is TextBox caja) caja.SelectAll();
        });
}
