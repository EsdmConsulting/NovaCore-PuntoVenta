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
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Clientes;
using NovaCoreESDM.Services.CobroTickets;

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
    private readonly TextBlock _aliasEtiqueta;

    // Clientes de mostrador (tabla aparte por sucursal, no tm_clientes).
    private readonly ListBox _mostradorLista;
    private readonly TextBlock _mostradorEstado;
    private readonly CobroTicketsService _cobroTickets = new();
    private CancellationTokenSource? _busquedaMostrador;
    private ClienteMostrador? _mostradorElegido;
    private bool _llenandoAlias;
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

    // Alta de cliente nuevo (no está en el sistema): se guarda al enviar.
    private readonly Button _nuevoClienteBoton;
    private readonly Border _nuevoClienteBorde;
    private readonly TextBox _nuevoNombre;
    private readonly TextBox _nuevoRfc;
    private readonly TextBox _nuevoCp;
    private readonly ComboBox _nuevoRegimen;
    private readonly ComboBox _nuevoUso;
    private readonly ClienteNuevoService _clienteNuevoService = new();
    private CatalogosFiscales _catalogos = CatalogosFiscales.Sat();
    private bool _modoClienteNuevo;
    private bool _enviando;
    // El mismo uuid en cada reintento: el servidor no duplica el cliente.
    private string _uuidAlta = Guid.NewGuid().ToString();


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
        _aliasEtiqueta = this.FindControl<TextBlock>("AliasEtiqueta")!;
        _mostradorLista = this.FindControl<ListBox>("MostradorListBox")!;
        _mostradorEstado = this.FindControl<TextBlock>("MostradorEstadoTextBlock")!;
        _lugar = this.FindControl<TextBox>("LugarTextBox")!;
        _observaciones = this.FindControl<TextBox>("ObservacionesTextBox")!;
        _telefono = this.FindControl<TextBox>("TelefonoTextBox")!;
        _correo = this.FindControl<TextBox>("CorreoTextBox")!;
        _errorBorde = this.FindControl<Border>("ErrorBorder")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;

        _nuevoClienteBoton = this.FindControl<Button>("NuevoClienteButton")!;
        _nuevoClienteBorde = this.FindControl<Border>("NuevoClienteBorder")!;
        _nuevoNombre = this.FindControl<TextBox>("NuevoNombreTextBox")!;
        _nuevoRfc = this.FindControl<TextBox>("NuevoRfcTextBox")!;
        _nuevoCp = this.FindControl<TextBox>("NuevoCpTextBox")!;
        _nuevoRegimen = this.FindControl<ComboBox>("NuevoRegimenComboBox")!;
        _nuevoUso = this.FindControl<ComboBox>("NuevoUsoComboBox")!;

        _nuevoRfc.TextChanged += (_, _) => FiltrarRegimenes();
        _nuevoRegimen.SelectionChanged += (_, _) => FiltrarUsos();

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
            _llenandoAlias = true;
            _alias.Text = string.IsNullOrWhiteSpace(clienteVenta.NombreComercial)
                ? clienteVenta.Nombre
                : clienteVenta.NombreComercial;
            _llenandoAlias = false;

            if (!clienteVenta.TieneRfcGenerico)
                ElegirCliente(clienteVenta, moverFoco: false);
        }

        _alias.TextChanged += (_, _) => AliasCambio();
        _alias.KeyDown += Alias_KeyDown;
        _mostradorLista.KeyDown += Mostrador_KeyDown;
        _mostradorLista.Tapped += (_, _) =>
        {
            if (_mostradorLista.SelectedItem is ClienteMostrador c)
                ElegirMostrador(c);
        };
        _alias.LostFocus += (_, _) =>
        {
            // Se oculta al salir del nombre, salvo que el foco pase a la lista.
            Dispatcher.UIThread.Post(() =>
            {
                if (!_mostradorLista.IsKeyboardFocusWithin && !_alias.IsFocused)
                    OcultarMostrador();
            }, DispatcherPriority.Background);
        };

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

        Closed += (_, _) =>
        {
            _busqueda?.Cancel();
            _busquedaMostrador?.Cancel();
        };
    }


    // =========================================================
    // TECLADO
    // =========================================================

    private void Ventana_KeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape when _mostradorLista.IsVisible:
                OcultarMostrador();
                _alias.Focus();
                e.Handled = true;
                break;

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
    // CLIENTES DE MOSTRADOR
    // =========================================================

    private bool EsMostrador => _factura.IsChecked != true;


    private void AliasCambio()
    {
        if (_llenandoAlias)
            return;

        var texto = (_alias.Text ?? string.Empty).Trim();

        // Si cambió el nombre del elegido, ya es otra persona (se guarda nueva).
        if (_mostradorElegido is not null &&
            !string.Equals(texto, _mostradorElegido.Nombre.Trim(), StringComparison.OrdinalIgnoreCase))
            _mostradorElegido = null;

        _busquedaMostrador?.Cancel();

        if (!EsMostrador || texto.Length < 2 || _mostradorElegido is not null)
        {
            OcultarMostrador();
            return;
        }

        _busquedaMostrador = new CancellationTokenSource();
        _ = BuscarMostradorAsync(texto, _busquedaMostrador.Token);
    }


    private async Task BuscarMostradorAsync(string texto, CancellationToken token)
    {
        try
        {
            await Task.Delay(250, token);

            var r = await _cobroTickets.BuscarClientesMostradorAsync(texto);
            if (token.IsCancellationRequested || !EsMostrador)
                return;

            // Sin la tabla en el servidor (o sin internet) no se avisa nada:
            // el envío sigue igual que siempre.
            var lista = r.Ok ? r.Data ?? new List<ClienteMostrador>() : new List<ClienteMostrador>();

            _mostradorLista.ItemsSource = lista;
            _mostradorLista.IsVisible = lista.Count > 0 && _alias.IsFocused;
            _mostradorEstado.Text = lista.Count > 0
                ? "↓ para elegir · Enter rellena sus datos · si es alguien nuevo, sigue escribiendo"
                : string.Empty;
            _mostradorEstado.IsVisible = _mostradorLista.IsVisible;
        }
        catch (TaskCanceledException)
        {
        }
    }


    private void Alias_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_mostradorLista.IsVisible || _mostradorLista.ItemCount == 0)
            return;

        if (e.Key == Key.Down)
        {
            _mostradorLista.SelectedIndex = 0;
            _mostradorLista.Focus();
            e.Handled = true;
        }
    }


    private void Mostrador_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && _mostradorLista.SelectedItem is ClienteMostrador c)
        {
            ElegirMostrador(c);
            e.Handled = true;
        }
        else if (e.Key == Key.Up && _mostradorLista.SelectedIndex <= 0)
        {
            _alias.Focus();
            e.Handled = true;
        }
    }


    /// <summary>Rellena nombre, teléfono, correo y lugar con lo guardado.</summary>
    private void ElegirMostrador(ClienteMostrador cliente)
    {
        _busquedaMostrador?.Cancel();
        _mostradorElegido = cliente;

        _llenandoAlias = true;
        _alias.Text = cliente.Nombre;
        _alias.CaretIndex = cliente.Nombre.Length;
        _llenandoAlias = false;

        if (!string.IsNullOrWhiteSpace(cliente.Telefono))
            _telefono.Text = cliente.Telefono;
        if (!string.IsNullOrWhiteSpace(cliente.Correo))
            _correo.Text = cliente.Correo;
        if (!string.IsNullOrWhiteSpace(cliente.LugarEntrega) && string.IsNullOrWhiteSpace(_lugar.Text))
            _lugar.Text = cliente.LugarEntrega;

        OcultarMostrador();
        Dispatcher.UIThread.Post(() => _lugar.Focus());
    }


    private void OcultarMostrador()
    {
        _mostradorLista.IsVisible = false;
        _mostradorEstado.IsVisible = false;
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
        _aliasEtiqueta.Text = conFactura
            ? "ALIAS / NOMBRE COMERCIAL"
            : "NOMBRE DEL CLIENTE (SE GUARDA PARA LA PRÓXIMA)";
        if (conFactura)
            OcultarMostrador();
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

            if (token.IsCancellationRequested || _modoClienteNuevo)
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
        SalirDeClienteNuevo();
        _nuevoClienteBoton.IsVisible = false;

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
        _nuevoClienteBoton.IsVisible = true;
        _buscarCliente.Focus();
    }


    // =========================================================
    // CLIENTE NUEVO
    // =========================================================

    private async void NuevoCliente_Click(object? sender, RoutedEventArgs e)
    {
        _busqueda?.Cancel();
        _modoClienteNuevo = true;
        _clienteFiscalElegido = null;
        _uuidAlta = Guid.NewGuid().ToString();

        // Lo que ya escribió en el buscador se aprovecha (RFC o nombre).
        var buscado = (_buscarCliente.Text ?? string.Empty).Trim().ToUpperInvariant();
        if (buscado.Length > 0)
        {
            if (CatalogosFiscales.RfcValido(buscado))
                _nuevoRfc.Text = buscado;
            else if (string.IsNullOrWhiteSpace(_nuevoNombre.Text))
                _nuevoNombre.Text = buscado;
        }

        _buscarCliente.IsVisible = false;
        _clientes.IsVisible = false;
        _busquedaEstado.IsVisible = false;
        _clienteElegidoBorde.IsVisible = false;
        _nuevoClienteBoton.IsVisible = false;
        _nuevoClienteBorde.IsVisible = true;
        OcultarError();
        ActualizarBoton();

        Dispatcher.UIThread.Post(() => _nuevoNombre.Focus());

        _catalogos = await _clienteNuevoService.CatalogosAsync();
        FiltrarRegimenes();
    }


    private void CancelarNuevoCliente_Click(object? sender, RoutedEventArgs e)
    {
        SalirDeClienteNuevo();
        _nuevoClienteBoton.IsVisible = true;
        _buscarCliente.IsVisible = true;
        _buscarCliente.Focus();
    }


    private void SalirDeClienteNuevo()
    {
        _modoClienteNuevo = false;
        _nuevoClienteBorde.IsVisible = false;
        OcultarError();
        ActualizarBoton();
    }


    /// <summary>RFC de 12 = persona moral, 13 = física: solo sus regímenes.</summary>
    private void FiltrarRegimenes()
    {
        var rfc = (_nuevoRfc.Text ?? string.Empty).Trim().ToUpperInvariant();
        var anterior = (_nuevoRegimen.SelectedItem as RegimenFiscalSat)?.Clave;

        var lista = rfc.Length switch
        {
            12 => _catalogos.Regimenes.Where(r => r.Aplica(personaMoral: true)).ToList(),
            13 => _catalogos.Regimenes.Where(r => r.Aplica(personaMoral: false)).ToList(),
            _ => _catalogos.Regimenes.ToList()
        };

        _nuevoRegimen.ItemsSource = lista;
        _nuevoRegimen.PlaceholderText = rfc.Length is 12 or 13
            ? (rfc.Length == 12 ? "Persona moral: elige su régimen" : "Persona física: elige su régimen")
            : "Elige el régimen";
        _nuevoRegimen.SelectedItem =
            lista.FirstOrDefault(r => r.Clave == anterior)
            ?? (rfc.Length == 12 ? lista.FirstOrDefault(r => r.Clave == "601") : null);

        FiltrarUsos();
    }


    private void FiltrarUsos()
    {
        var regimen = (_nuevoRegimen.SelectedItem as RegimenFiscalSat)?.Clave;
        var anterior = (_nuevoUso.SelectedItem as UsoCfdiSat)?.Clave;

        var lista = regimen is null
            ? new List<UsoCfdiSat>()
            : _catalogos.Usos.Where(u => u.Regimenes.Contains(regimen)).ToList();

        _nuevoUso.ItemsSource = lista;
        _nuevoUso.PlaceholderText = regimen is null ? "Elige el régimen primero" : "Elige el uso";
        _nuevoUso.SelectedItem =
            lista.FirstOrDefault(u => u.Clave == anterior)
            ?? lista.FirstOrDefault(u => u.Clave == "G03")
            ?? lista.FirstOrDefault(u => u.Clave == "S01");
    }


    private static readonly string[] RegimenesSocietarios =
    {
        " S.A. DE C.V.", " SA DE CV", " S.A.", " S. DE R.L.", " S DE RL", " S.A.P.I.", " SAPI DE CV",
        " S.C.", " A.C.", " S.A.S.", " SAS DE CV", " DE C.V.", " DE CV"
    };


    /// <summary>Valida lo capturado; devuelve el error o null.</summary>
    private string? ValidarClienteNuevo(out NuevoClienteRequest request)
    {
        var nombre = string.Join(' ', (_nuevoNombre.Text ?? string.Empty)
            .ToUpperInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var rfc = (_nuevoRfc.Text ?? string.Empty).Trim().ToUpperInvariant().Replace(" ", "").Replace("-", "");
        var cp = (_nuevoCp.Text ?? string.Empty).Trim();
        var regimen = _nuevoRegimen.SelectedItem as RegimenFiscalSat;
        var uso = _nuevoUso.SelectedItem as UsoCfdiSat;

        request = new NuevoClienteRequest
        {
            UuidOperacion = _uuidAlta,
            IdTurno = PosSession.IdTurno,
            IdCaja = PosSession.IdCaja,
            Nombre = nombre,
            Rfc = rfc,
            CodigoPostal = cp,
            RegimenFiscal = regimen?.Clave ?? string.Empty,
            UsoCfdi = uso?.Clave ?? string.Empty
        };

        if (nombre.Length < 3)
        {
            _nuevoNombre.Focus();
            return "Escribe el nombre o razón social del cliente, como viene en su constancia.";
        }

        if (RegimenesSocietarios.Any(r => (" " + nombre).EndsWith(r, StringComparison.Ordinal)))
        {
            _nuevoNombre.Focus();
            return "Quita el régimen societario del nombre (por ejemplo «S.A. DE C.V.»): el SAT lo rechaza en CFDI 4.0.";
        }

        if (CatalogosFiscales.EsRfcGenerico(rfc))
        {
            _nuevoRfc.Focus();
            return "Con el RFC genérico no se puede facturar. Pide el RFC del cliente o cambia a Mostrador con F4.";
        }

        if (!CatalogosFiscales.RfcValido(rfc))
        {
            _nuevoRfc.Focus();
            return "El RFC no es válido: 12 caracteres para empresa, 13 para persona física.";
        }

        if (cp.Length != 5 || !cp.All(char.IsDigit))
        {
            _nuevoCp.Focus();
            return "El código postal fiscal debe tener 5 dígitos.";
        }

        if (regimen is null || !regimen.Aplica(personaMoral: rfc.Length == 12))
        {
            _nuevoRegimen.Focus();
            return "Elige el régimen fiscal del cliente (viene en su constancia).";
        }

        if (uso is null)
        {
            _nuevoUso.Focus();
            return "Elige el uso de CFDI.";
        }

        return null;
    }


    // =========================================================
    // ENVIAR
    // =========================================================

    private void ActualizarBoton()
    {
        var caja = _lista.SelectedItem as CajaCobro;

        _enviar.IsEnabled = caja is not null && !_enviando;
        _textoEnviar.Text = caja is null
            ? "Elige una caja"
            : _enviando
                ? "Guardando cliente…"
                : _modoClienteNuevo && _factura.IsChecked == true
                    ? $"Guardar cliente y enviar a {caja.Codigo}"
                    : $"Enviar a {caja.Codigo} e imprimir pase";
    }


    private async void Enviar()
    {
        if (_enviando || _lista.SelectedItem is not CajaCobro caja)
            return;

        var conFactura = _factura.IsChecked == true;

        if (conFactura && _modoClienteNuevo)
        {
            if (!await GuardarClienteNuevoAsync())
                return;

            // Ya existía: se muestra el registrado para que lo confirme.
            if (_clienteFiscalElegido is null)
                return;
        }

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
        Datos.IdClienteMostrador = !conFactura && _mostradorElegido is not null ? _mostradorElegido.Id : 0;

        CajaElegida = caja;
        Close(true);
    }


    /// <summary>
    /// Da de alta el cliente nuevo. true = se puede seguir con el envío;
    /// si ya existía se elige el registrado y se pide confirmar (Enviar otra vez).
    /// </summary>
    private async Task<bool> GuardarClienteNuevoAsync()
    {
        var error = ValidarClienteNuevo(out var request);
        if (error is not null)
        {
            MostrarError(error);
            return false;
        }

        var telefono = new string((_telefono.Text ?? string.Empty).Where(char.IsDigit).ToArray());
        var correo = _correo.Text?.Trim() ?? string.Empty;

        if (correo.Length > 0 && !CorreoValido(correo))
        {
            MostrarError("El correo no parece válido (o déjalo vacío).");
            _correo.Focus();
            return false;
        }

        request.Telefono = telefono.Length == 10 ? telefono : null;
        request.Correo = correo.Length > 0 ? correo : null;

        _enviando = true;
        OcultarError();
        ActualizarBoton();

        try
        {
            var respuesta = await _clienteNuevoService.CrearAsync(request);

            if (!respuesta.Ok || respuesta.Data is not { Id: > 0 } cliente)
            {
                MostrarError(respuesta.Msg ?? "No fue posible dar de alta el cliente.");
                return false;
            }

            ElegirCliente(cliente, moverFoco: false);

            if (string.Equals(respuesta.Codigo, "CLIENTE_EXISTENTE", StringComparison.OrdinalIgnoreCase))
            {
                MostrarError($"Ese RFC ya estaba registrado como «{cliente.Nombre}». Revisa que sea el cliente y presiona Enviar otra vez.");
                return false;
            }

            return true;
        }
        finally
        {
            _enviando = false;
            ActualizarBoton();
        }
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
        // El aviso está al final del panel con scroll: que se vea.
        Dispatcher.UIThread.Post(() => _errorBorde.BringIntoView(), DispatcherPriority.Background);
    }


    private void OcultarError() => _errorBorde.IsVisible = false;


    private void Enviar_Click(object? sender, RoutedEventArgs e) => Enviar();

    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);
}
