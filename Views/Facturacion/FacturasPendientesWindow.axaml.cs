using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.Facturacion;
using NovaCoreESDM.Services.Facturacion;

namespace NovaCoreESDM.Views.Facturacion;

/// <summary>Ventas cobradas con factura PENDIENTE o con ERROR del SAT: reintentar desde la caja.</summary>
public partial class FacturasPendientesWindow : Window
{
    private readonly FacturacionPosService _servicio = new();
    private readonly ListBox _lista;
    private readonly ProgressBar _cargando;
    private readonly TextBlock _mensaje;
    private readonly Button _timbrar;


    public FacturasPendientesWindow()
    {
        AvaloniaXamlLoader.Load(this);

        _lista = this.FindControl<ListBox>("FacturasListBox")!;
        _cargando = this.FindControl<ProgressBar>("CargandoBar")!;
        _mensaje = this.FindControl<TextBlock>("MensajeTextBlock")!;
        _timbrar = this.FindControl<Button>("TimbrarButton")!;

        _lista.SelectionChanged += (_, _) => _timbrar.IsEnabled = _lista.SelectedItem is FacturaPendiente;
        _lista.DoubleTapped += async (_, _) => await TimbrarAsync();

        KeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5)
            {
                e.Handled = true;
                await CargarAsync();
            }
        };

        Opened += async (_, _) => await CargarAsync();
    }


    private async Task CargarAsync()
    {
        _cargando.IsVisible = true;
        _mensaje.Text = string.Empty;

        var respuesta = await _servicio.ObtenerPendientesAsync();

        _cargando.IsVisible = false;

        if (!respuesta.Ok)
        {
            _lista.ItemsSource = null;
            _mensaje.Text = respuesta.Msg ?? "No fue posible consultar las facturas pendientes.";
            return;
        }

        var lista = respuesta.Data ?? new List<FacturaPendiente>();
        _lista.ItemsSource = lista;
        _mensaje.Text = lista.Count == 0
            ? "No hay facturas pendientes en esta caja. ✓"
            : lista.Count == 1 ? "1 factura pendiente." : $"{lista.Count} facturas pendientes.";

        if (lista.Count > 0)
        {
            _lista.SelectedIndex = 0;
            _lista.Focus();
        }
    }


    private async Task TimbrarAsync()
    {
        if (_lista.SelectedItem is not FacturaPendiente factura)
            return;

        var ventana = new FacturarVentaWindow(factura.IdVenta, factura.FolioTicket ?? string.Empty, factura.Total);
        await ventana.ShowDialog<bool>(this);

        await CargarAsync();
    }


    private async void Timbrar_Click(object? sender, RoutedEventArgs e) => await TimbrarAsync();

    private async void Actualizar_Click(object? sender, RoutedEventArgs e) => await CargarAsync();

    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close();
}
