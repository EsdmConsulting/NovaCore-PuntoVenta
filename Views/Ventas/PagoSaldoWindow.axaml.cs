using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NovaCoreESDM.Models.Saldos;
using NovaCoreESDM.Services.Saldos;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Cobro con el saldo de un cliente: 1) se elige al cliente (llega escrito
/// el de la venta o el del ticket), 2) se ve cuánto tiene y se usa hasta
/// lo que falta por cobrar. Lo que no alcance se cobra con otro método.
/// Regresa true con <see cref="Cliente"/> e <see cref="Importe"/>.
/// </summary>
public partial class PagoSaldoWindow : Window
{
    private readonly SaldosService _saldos = new();
    private readonly decimal _porCobrar;
    private int _version;
    private bool _trabajando;

    private ClienteSaldo? _elegido;

    public ClienteSaldo? Cliente { get; private set; }
    public decimal Importe { get; private set; }


    public PagoSaldoWindow() : this(500m, null) { }

    public PagoSaldoWindow(decimal porCobrar, string? nombreSugerido)
    {
        InitializeComponent();
        _porCobrar = porCobrar;
        PorCobrarTextBlock.Text = $"${porCobrar:N2}";

        BusquedaTextBox.TextChanged += (_, _) => _ = BuscarAsync((BusquedaTextBox.Text ?? string.Empty).Trim());
        MontoTextBox.TextChanged += (_, _) => ActualizarResumen();
        ClientesListBox.DoubleTapped += async (_, _) => await ElegirAsync();

        var nombre = (nombreSugerido ?? string.Empty).Trim();
        Opened += (_, _) =>
        {
            BusquedaTextBox.Text = nombre;
            BusquedaTextBox.CaretIndex = nombre.Length;
            BusquedaTextBox.Focus();
            if (nombre.Length < 2)
                EstadoBusquedaTextBlock.Text = "Escribe al menos 2 letras. Se completa solo.";
        };
    }


    // ---------------- Paso 1: buscar ----------------

    private async Task BuscarAsync(string texto)
    {
        var version = ++_version;

        if (texto.Length < 2)
        {
            ClientesListBox.ItemsSource = null;
            ClientesListBox.IsVisible = false;
            EstadoBusquedaTextBlock.Text = "Escribe al menos 2 letras. Se completa solo.";
            return;
        }

        await Task.Delay(250);
        if (version != _version) return;

        EstadoBusquedaTextBlock.Text = "Buscando…";
        var r = await _saldos.BuscarClientesAsync(texto);
        if (version != _version) return;

        if (!r.Ok)
        {
            ClientesListBox.ItemsSource = null;
            ClientesListBox.IsVisible = false;
            EstadoBusquedaTextBlock.Text = r.Msg ?? "No fue posible buscar.";
            return;
        }

        // Primero los que tienen saldo.
        var lista = (r.Data ?? new()).OrderByDescending(c => c.TieneSaldo).ToList();
        ClientesListBox.ItemsSource = lista;
        ClientesListBox.IsVisible = lista.Count > 0;
        ClientesListBox.SelectedIndex = lista.Count > 0 ? 0 : -1;

        EstadoBusquedaTextBlock.Text = lista.Count == 0
            ? "No se encontró ningún cliente. Prueba con otra parte del nombre, el RFC o el teléfono."
            : "↑ ↓ para elegir · Enter para usar su saldo";
    }


    private async Task ElegirAsync()
    {
        if (ClientesListBox.SelectedItem is not ClienteSaldo cliente || _trabajando)
            return;

        OcultarError();
        Trabajando(true);

        // Saldo al momento (la lista pudo quedar vieja).
        var r = await _saldos.EstadoAsync(cliente.Id);
        Trabajando(false);

        if (!r.Ok || r.Data is null)
        {
            Error(r.Msg ?? "No fue posible consultar el saldo del cliente.");
            return;
        }

        cliente.Saldo = r.Data.Saldo;

        if (cliente.Saldo <= 0)
        {
            Error(r.Data.SaldoPendiente > 0
                ? $"{cliente.Nombre} tiene ${r.Data.SaldoPendiente:N2} por validar, pero todavía no lo puede usar."
                : $"{cliente.Nombre} no tiene saldo. Puede depositar en «Saldos de clientes» (Ctrl+F7).");
            return;
        }

        _elegido = cliente;
        ClienteTextBlock.Text = cliente.TextoNombre;
        DetalleTextBlock.Text = cliente.TextoDetalle;
        SaldoTextBlock.Text = $"${cliente.Saldo:N2}";
        MontoTextBox.Text = Math.Min(cliente.Saldo, _porCobrar).ToString("N2", CultureInfo.InvariantCulture);

        PanelBuscar.IsVisible = false;
        PanelMonto.IsVisible = true;
        ActualizarResumen();

        Dispatcher.UIThread.Post(() => { MontoTextBox.Focus(); MontoTextBox.SelectAll(); });
    }


    private void OtroCliente_Click(object? sender, RoutedEventArgs e)
    {
        _elegido = null;
        PanelMonto.IsVisible = false;
        PanelBuscar.IsVisible = true;
        PagarButton.IsEnabled = false;
        OcultarError();
        Dispatcher.UIThread.Post(() => { BusquedaTextBox.Focus(); BusquedaTextBox.SelectAll(); });
    }


    // ---------------- Paso 2: monto ----------------

    private decimal? LeerMonto()
    {
        var limpio = (MontoTextBox.Text ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v > 0
            ? Math.Round(v, 2)
            : null;
    }


    private void ActualizarResumen()
    {
        if (_elegido is null)
            return;

        var monto = LeerMonto() ?? 0m;
        PagarButton.IsEnabled = monto > 0 && monto <= _elegido.Saldo && monto <= _porCobrar;
        PagarButton.Content = monto > 0 ? $"Pagar ${monto:N2} con saldo (Enter)" : "Pagar con saldo (Enter)";

        if (monto > _elegido.Saldo)
            ResumenTextBlock.Text = $"No le alcanza: solo tiene ${_elegido.Saldo:N2}.";
        else if (monto > _porCobrar)
            ResumenTextBlock.Text = $"Es más de lo que falta por cobrar (${_porCobrar:N2}).";
        else if (monto <= 0)
            ResumenTextBlock.Text = "Escribe cuánto se paga con su saldo.";
        else
        {
            var falta = _porCobrar - monto;
            var queda = _elegido.Saldo - monto;
            ResumenTextBlock.Text = falta > 0
                ? $"Le quedarán ${queda:N2} de saldo. Faltan ${falta:N2}: se cobran después con otro método."
                : $"Cubre toda la venta. Le quedarán ${queda:N2} de saldo.";
        }
    }


    private void Pagar_Click(object? sender, RoutedEventArgs e) => Pagar();

    private void Pagar()
    {
        if (_elegido is null || !PagarButton.IsEnabled)
            return;

        Cliente = _elegido;
        Importe = LeerMonto() ?? 0m;
        Close(true);
    }


    private void Regresar_Click(object? sender, RoutedEventArgs e) => Close(false);


    protected override async void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                if (PanelMonto.IsVisible) OtroCliente_Click(this, new RoutedEventArgs());
                else Close(false);
                return;

            case Key.Enter:
                e.Handled = true;
                if (PanelMonto.IsVisible) Pagar();
                else await ElegirAsync();
                return;

            case Key.Down or Key.Up when PanelBuscar.IsVisible && ClientesListBox.ItemCount > 0:
                e.Handled = true;
                var i = ClientesListBox.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                ClientesListBox.SelectedIndex = Math.Clamp(i, 0, ClientesListBox.ItemCount - 1);
                ClientesListBox.ScrollIntoView(ClientesListBox.SelectedIndex);
                return;
        }

        base.OnKeyDown(e);
    }


    private void Trabajando(bool si)
    {
        _trabajando = si;
        Avance.IsVisible = si;
    }

    private void Error(string texto)
    {
        ErrorTextBlock.Text = texto;
        ErrorBorder.IsVisible = true;
    }

    private void OcultarError() => ErrorBorder.IsVisible = false;
}
