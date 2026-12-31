using System;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Documentos;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.ViewModels.Documentos;
using NovaCoreESDM.Views.Saldos;

namespace NovaCoreESDM.Views.Documentos;

/// <summary>Cotizaciones / Remisiones que se pagan en caja. Todo con teclado.</summary>
public partial class DocumentosCobroView : UserControl
{
    private readonly TicketVentaService _tickets = new();
    private DocumentosCobroViewModel? _vm;

    private readonly TextBox _busqueda;
    private readonly ListBox _documentos;
    private readonly TextBox _monto;
    private readonly TextBox _referencia;


    public DocumentosCobroView()
    {
        AvaloniaXamlLoader.Load(this);

        _busqueda = this.FindControl<TextBox>("BusquedaTextBox")!;
        _documentos = this.FindControl<ListBox>("DocumentosListBox")!;
        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _referencia = this.FindControl<TextBox>("ReferenciaTextBox")!;

        // Desde la búsqueda: ↓ baja a la lista, Enter abre el elegido.
        _busqueda.KeyDown += async (_, e) =>
        {
            if (_vm is null) return;

            if (e.Key == Key.Down && _documentos.ItemCount > 0)
            {
                _documentos.SelectedIndex = Math.Max(0, _documentos.SelectedIndex);
                _documentos.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                await _vm.AbrirDocumentoAsync(_documentos.SelectedItem as DocumentoPorCobrar);
            }
        };

        _documentos.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _vm is not null && _documentos.SelectedItem is DocumentoPorCobrar d)
            {
                e.Handled = true;
                await _vm.AbrirDocumentoAsync(d);
            }
        };
        _documentos.DoubleTapped += async (_, _) =>
        {
            if (_vm is not null && _documentos.SelectedItem is DocumentoPorCobrar d)
                await _vm.AbrirDocumentoAsync(d);
        };

        // Enter en monto: si pide referencia, salta a ella; si no, agrega el pago.
        _monto.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || _vm is null) return;
            e.Handled = true;
            if (_vm.PideReferencia && string.IsNullOrWhiteSpace(_vm.Referencia))
                Enfocar(_referencia);
            else
                await _vm.AgregarPagoCommand.ExecuteAsync(null);
        };
        _referencia.KeyDown += async (_, e) =>
        {
            if (e.Key != Key.Enter || _vm is null) return;
            e.Handled = true;
            await _vm.AgregarPagoCommand.ExecuteAsync(null);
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
            _vm.SolicitarCancelacion = null;
            _vm.Imprimir = null;
        }

        _vm = DataContext as DocumentosCobroViewModel;

        if (_vm is not null)
        {
            _vm.EnfocarMonto = () => Enfocar(_monto);
            _vm.EnfocarBusqueda = () => Enfocar(_busqueda);
            _vm.SolicitarConfirmacion = ConfirmarAsync;
            _vm.SolicitarRevisionTarjeta = (importe, debito, referencia, cliente) =>
                NovaCoreESDM.Views.Ventas.ConfirmarTarjetaWindow.RevisarAsync(this, importe, debito, referencia, cliente);
            _vm.SolicitarCancelacion = CancelacionAsync;
            _vm.Imprimir = ImprimirAsync;
        }
    }


    private async void Pantalla_KeyDown(object? sender, KeyEventArgs e)
    {
        if (_vm is null) return;

        switch (e.Key)
        {
            case Key.F2:
                e.Handled = true;
                await _vm.CambiarDocumentoCommand.ExecuteAsync(null);
                break;
            case Key.F10:
                e.Handled = true;
                await _vm.CobrarAsync();
                break;
            case Key.Escape when _vm.HayDocumento && !_vm.EstaCargando:
                e.Handled = true;
                await _vm.CambiarDocumentoCommand.ExecuteAsync(null);
                break;
        }
    }


    private async Task<bool> ConfirmarAsync(string titulo, string renglones, string? aviso)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return true;

        return await new ConfirmarSaldoWindow(titulo, renglones, aviso).ShowDialog<bool>(owner);
    }


    private async Task<(string Motivo, string Usuario, string Password)?> CancelacionAsync(CobroDocumento cobro)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var ventana = new CancelarCobroDocumentoWindow(
            $"{cobro.TextoFolio} · {cobro.TextoDocumento}{Environment.NewLine}{cobro.Cliente?.Nombre}{Environment.NewLine}{cobro.TextoEstado}: {cobro.TextoMonto}");

        return await ventana.ShowDialog<bool>(owner)
            ? (ventana.Motivo, ventana.Usuario, ventana.Password)
            : null;
    }


    private async Task<bool> ImprimirAsync(CobroDocumento c)
    {
        try { return await _tickets.ImprimirCobroDocumentoAsync(c); }
        catch (Exception ex) { Console.WriteLine($"COBRO REGISTRADO, PERO FALLÓ LA IMPRESIÓN: {ex.Message}"); return false; }
    }


    private static void Enfocar(Control control) =>
        Dispatcher.UIThread.Post(() =>
        {
            control.Focus();
            if (control is TextBox caja) caja.SelectAll();
        });
}
