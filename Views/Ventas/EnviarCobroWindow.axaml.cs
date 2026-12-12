using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.Clientes;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Services.Clientes;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Enviar el ticket a otra caja (F6): datos del pedido (factura sí/no con F4,
/// alias, lugar de entrega, observaciones, contacto) y la caja donde paga.
/// Todo es opcional en mostrador; con factura se exige un cliente con RFC.
/// </summary>
public partial class EnviarCobroWindow : Window
{
    public CajaCobro? CajaElegida { get; private set; }

    public DatosPedidoEnvio Datos { get; } = new();

    private readonly ListBox _lista;
    private readonly Button _enviar;
    private readonly TextBlock _textoEnviar;

    private readonly ToggleButton _mostrador;
    private readonly ToggleButton _factura;
    private readonly StackPanel _facturaPanel;
    private readonly TextBox _buscarCliente;
    private readonly ListBox _clientes;
    private readonly Border _clienteElegidoBorde;
    private readonly TextBlock _clienteNombre;
    private readonly TextBlock _clienteFiscal;
    private readonly TextBlock _busquedaEstado;
    private readonly TextBox _alias;
    private readonly TextBox _lugar;
    private readonly TextBox _observaciones;
    private readonly TextBox _telefono;
    private readonly TextBox _correo;
    private readonly Border _errorBorde;
    private readonly TextBlock _error;

    private readonly ClientesService _clientesService = new();
    private CancellationTokenSource? _busqueda;
    private ClientePos? _clienteFiscalElegido;
    private readonly ClientePos? _clienteVenta;


    // Constructor sin parámetros para el diseñador.
    public EnviarCobroWindow() : this(new List<CajaCobro>(), 0m) { }


    public EnviarCobroWindow(
        IReadOnlyList<CajaCobro> cajas,
        decimal total,
        int productos = 0,
        ClientePos? clienteVenta = null)
    {
        AvaloniaXamlLoader.Load(this);

        _lista = this.FindControl<ListBox>("CajasListBox")!;
        _enviar = this.FindControl<Button>("EnviarButton")!;
        _textoEnviar = this.FindControl<TextBlock>("EnviarTextBlock")!;

        _mostrador = this.FindControl<ToggleButton>("MostradorToggle")!;
        _factura = this.FindControl<ToggleButton>("FacturaToggle")!;
        _facturaPanel = this.FindControl<StackPanel>("FacturaPanel")!;
        _buscarCliente = this.FindControl<TextBox>("BuscarClienteTextBox")!;
        _clientes = this.FindControl<ListBox>("ClientesListBox")!;
        _clienteElegidoBorde = this.FindControl<Border>("ClienteElegidoBorder")!;
        _clienteNombre = this.FindControl<TextBlock>("ClienteNombreTextBlock")!;
        _clienteFiscal = this.FindControl<TextBlock>("ClienteFiscalTextBlock")!;
        _busquedaEstado = this.FindControl<TextBlock>("BusquedaTextBlock")!;
        _alias = this.FindControl<TextBox>("AliasTextBox")!;
        _lugar = this.FindControl<TextBox>("LugarTextBox")!;
        _observaciones = this.FindControl<TextBox>("ObservacionesTextBox")!;
        _telefono = this.FindControl<TextBox>("TelefonoTextBox")!;
        _correo = this.FindControl<TextBox>("CorreoTextBox")!;
        _errorBorde = this.FindControl<Border>("ErrorBorder")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;

        _clienteVenta = clienteVenta;

        this.FindControl<TextBlock>("TotalTextBlock")!.Text = $"${total:N2}";

        this.FindControl<TextBlock>("DetalleTextBlock")!.Text =
            (productos switch
            {
                0 => string.Empty,
                1 => "1 producto · ",
                _ => $"{productos} productos · "
            }) +
            (cajas.Count == 1 ? "1 caja con turno abierto" : $"{cajas.Count} cajas con turno abierto");

        // La que tiene menos fila se sugiere y queda marcada.
        var sugerida = cajas.OrderBy(c => c.Pendientes).FirstOrDefault();

        foreach (var caja in cajas)
            caja.EsSugerida = cajas.Count > 1 && ReferenceEquals(caja, sugerida);

        _lista.ItemsSource = cajas;
        _lista.SelectedItem = sugerida;
        ActualizarBoton();

        _lista.SelectionChanged += (_, _) => ActualizarBoton();
        _lista.DoubleTapped += (_, _) => Enviar();

        // La venta ya traía un cliente: se usa como alias y, si tiene RFC
        // real, queda listo por si piden factura.
        if (clienteVenta is not null)
        {
            _alias.Text = string.IsNullOrWhiteSpace(clienteVenta.NombreComercial)
                ? clienteVenta.Nombre
                : clienteVenta.NombreComercial;

            if (!clienteVenta.TieneRfcGenerico)
                ElegirCliente(clienteVenta, moverFoco: false);
        }

        _buscarCliente.TextChanged += (_, _) => ProgramarBusqueda();
        _buscarCliente.KeyDown += BuscarCliente_KeyDown;
        _clientes.KeyDown += Clientes_KeyDown;
        _clientes.Tapped += (_, _) =>
        {
            if (_clientes.SelectedItem is ClientePos cliente)
                ElegirCliente(cliente);
        };

        KeyDown += Ventana_KeyDown;

        Opened += (_, _) =>
        {
            _alias.Focus();
            _alias.SelectAll();
        };

        Closed += (_, _) => _busqueda?.Cancel();
    }


    // =========================================================
    // TECLADO
    // =========================================================

    private void Ventana_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.F4:
                CambiarModo(!(_factura.IsChecked == true));
                e.Handled = true;
                break;

            // Cambiar de caja sin salir del campo donde se escribe.
            case Key.PageDown:
                MoverCaja(1);
                e.Handled = true;
                break;

            case Key.PageUp:
                MoverCaja(-1);
                e.Handled = true;
                break;
        }
    }


    private void MoverCaja(int paso)
    {
        var total = _lista.ItemCount;
        if (total == 0)
            return;

        var indice = Math.Clamp(_lista.SelectedIndex + paso, 0, total - 1);
        _lista.SelectedIndex = indice;
        _lista.ScrollIntoView(indice);
    }


    private void BuscarCliente_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_clientes.IsVisible || _clientes.ItemCount == 0)
            return;

        if (e.Key == Key.Down)
        {
            _clientes.SelectedIndex = 0;
            _clientes.Focus();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            // Enter en el buscador elige el primero (no envía).
            if (_clientes.Items.Cast<object>().FirstOrDefault() is ClientePos primero)
                ElegirCliente(primero);
            e.Handled = true;
        }
    }


    private void Clientes_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _clientes.SelectedItem is ClientePos cliente)
        {
            ElegirCliente(cliente);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _clientes.SelectedIndex <= 0)
        {
            _buscarCliente.Focus();
            e.Handled = true;
        }
    }


    // =========================================================
    // FACTURA SÍ / NO
    // =========================================================

    private void Mostrador_Click(object? sender, RoutedEventArgs e) => CambiarModo(false);

    private void Factura_Click(object? sender, RoutedEventArgs e) => CambiarModo(true);


    private void CambiarModo(bool conFactura)
    {
        _factura.IsChecked = conFactura;
        _mostrador.IsChecked = !conFactura;
        _facturaPanel.IsVisible = conFactura;
        OcultarError();

        if (!conFactura)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            if (_clienteFiscalElegido is null)
                _buscarCliente.Focus();
            else
                _alias.Focus();
        });
    }


    private void ProgramarBusqueda()
    {
        _busqueda?.Cancel();
        _busqueda = new CancellationTokenSource();
        var token = _busqueda.Token;
        var texto = _buscarCliente.Text?.Trim() ?? string.Empty;

        if (texto.Length < 2)
        {
            _clientes.ItemsSource = null;
            _clientes.IsVisible = false;
            _busquedaEstado.IsVisible = false;
            return;
        }

        _ = BuscarAsync(texto, token);
    }


    private async Task BuscarAsync(string texto, CancellationToken token)
    {
        try
        {
            await Task.Delay(280, token);

            _busquedaEstado.Text = "Buscando…";
            _busquedaEstado.IsVisible = true;

            var respuesta = await _clientesService.BuscarClientesAsync(texto);

            if (token.IsCancellationRequested)
                return;

            var lista = respuesta.Data ?? new List<ClientePos>();

            _clientes.ItemsSource = lista;
            _clientes.IsVisible = lista.Count > 0;

            _busquedaEstado.Text = respuesta.Res != 1
                ? respuesta.Msg ?? "No fue posible buscar clientes."
                : lista.Count == 0 ? "Sin resultados." : string.Empty;
            _busquedaEstado.IsVisible = !string.IsNullOrEmpty(_busquedaEstado.Text);
        }
        catch (TaskCanceledException)
        {
        }
    }


    private void ElegirCliente(ClientePos cliente, bool moverFoco = true)
    {
        _clienteFiscalElegido = cliente;

        _clienteNombre.Text = cliente.Nombre;
        _clienteFiscal.Text = string.IsNullOrWhiteSpace(cliente.TextoFiscal)
            ? "Sin RFC registrado"
            : cliente.TextoFiscal;

        _clienteElegidoBorde.IsVisible = true;
        _buscarCliente.IsVisible = false;
        _clientes.IsVisible = false;
        _busquedaEstado.IsVisible = false;

        // Autollenado (editable) con lo que tiene el cliente.
        if (string.IsNullOrWhiteSpace(_alias.Text))
            _alias.Text = string.IsNullOrWhiteSpace(cliente.NombreComercial) ? cliente.Nombre : cliente.NombreComercial;
        if (string.IsNullOrWhiteSpace(_telefono.Text) && !string.IsNullOrWhiteSpace(cliente.Telefono))
            _telefono.Text = cliente.Telefono;
        if (string.IsNullOrWhiteSpace(_correo.Text) && !string.IsNullOrWhiteSpace(cliente.Correo))
            _correo.Text = cliente.Correo;

        OcultarError();

        if (moverFoco)
            Dispatcher.UIThread.Post(() => _lugar.Focus());
    }


    private void CambiarCliente_Click(object? sender, RoutedEventArgs e)
    {
        _clienteFiscalElegido = null;
        _clienteElegidoBorde.IsVisible = false;
        _buscarCliente.IsVisible = true;
        _buscarCliente.Text = string.Empty;
        _buscarCliente.Focus();
    }


    // =========================================================
    // ENVIAR
    // =========================================================

    private void ActualizarBoton()
    {
        var caja = _lista.SelectedItem as CajaCobro;

        _enviar.IsEnabled = caja is not null;
        _textoEnviar.Text = caja is null
            ? "Elige una caja"
            : $"Enviar a {caja.Codigo} e imprimir pase";
    }


    private void Enviar()
    {
        if (_lista.SelectedItem is not CajaCobro caja)
            return;

        var conFactura = _factura.IsChecked == true;

        if (conFactura)
        {
            if (_clienteFiscalElegido is null)
            {
                MostrarError("Con factura hay que elegir el cliente fiscal (busca por nombre o RFC), o cambia a Mostrador con F4.");
                _buscarCliente.Focus();
                return;
            }

            if (_clienteFiscalElegido.TieneRfcGenerico)
            {
                MostrarError("Ese cliente no tiene RFC para facturar. Elige otro o cambia a Mostrador con F4.");
                return;
            }
        }

        var telefono = new string((_telefono.Text ?? string.Empty).Where(char.IsDigit).ToArray());

        if (telefono.Length > 0 && telefono.Length < 10)
        {
            MostrarError("El teléfono debe tener 10 dígitos (o déjalo vacío).");
            _telefono.Focus();
            return;
        }

        var correo = _correo.Text?.Trim() ?? string.Empty;

        if (correo.Length > 0 && !CorreoValido(correo))
        {
            MostrarError("El correo no parece válido (o déjalo vacío).");
            _correo.Focus();
            return;
        }

        Datos.RequiereFactura = conFactura;
        // Sin factura se respeta el cliente que ya traía la venta.
        Datos.Cliente = conFactura ? _clienteFiscalElegido : _clienteVenta;
        Datos.Alias = _alias.Text?.Trim() ?? string.Empty;
        Datos.LugarEntrega = _lugar.Text?.Trim() ?? string.Empty;
        Datos.Observaciones = _observaciones.Text?.Trim() ?? string.Empty;
        Datos.Telefono = telefono;
        Datos.Correo = correo;

        CajaElegida = caja;
        Close(true);
    }


    private static bool CorreoValido(string correo)
    {
        try
        {
            var direccion = new MailAddress(correo);
            return direccion.Address == correo && correo.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }


    private void MostrarError(string mensaje)
    {
        _error.Text = mensaje;
        _errorBorde.IsVisible = true;
    }


    private void OcultarError() => _errorBorde.IsVisible = false;


    private void Enviar_Click(object? sender, RoutedEventArgs e) => Enviar();

    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);
}
