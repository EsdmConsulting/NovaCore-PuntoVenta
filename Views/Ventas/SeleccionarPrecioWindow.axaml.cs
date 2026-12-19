using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

using CommunityToolkit.Mvvm.ComponentModel;

using NovaCoreESDM.Controls;
using NovaCoreESDM.Models;
using NovaCoreESDM.Services.Precios;



namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Elegir el precio de una línea (con autorización de administrador, CHG-0004).
///
/// Precios por sucursal (SQL 160 en el servidor):
///  · Además de los precios del catálogo salen los que se crearon en esta
///    sucursal, y se pueden crear nuevos con nombre propio.
///  · El precio elegido se queda, si está marcada la casilla, como el precio
///    con el que entra ese producto en todas las cajas de la sucursal.
///  · "Otro" es solo para esta venta y nunca queda predeterminado.
/// </summary>
public partial class SeleccionarPrecioWindow : Window
{
    private static readonly string[] NombresReservados = { "MENUDEO", "ESPECIAL", "PROMOCION", "OTRO" };
    private static readonly Regex NombreValido = new(@"^[A-Z0-9ÁÉÍÓÚÜÑ][A-Z0-9ÁÉÍÓÚÜÑ .\-/]*$");

    private readonly DetalleVenta _detalle;
    private readonly int _idVenta;
    private readonly PreciosPresentacionService _preciosService;
    private readonly List<OpcionPrecioViewModel> _opciones = new();
    private bool _normalizandoPrecio;
    private bool _cargada;

    // Al agregar el producto: solo los precios de la lista, sin «Otro»,
    // sin crear precio y sin dejar predeterminado (eso pide autorización).
    private readonly bool _soloLista;

    public SeleccionarPrecioWindow(DetalleVenta detalle, int idVenta, bool soloLista = false)
    {
        InitializeComponent();

        _detalle = detalle;
        _idVenta = idVenta;
        _soloLista = soloLista;

        if (soloLista)
        {
            TxtEncabezado.Text = "¿CON QUÉ PRECIO ENTRA?";
            BtnCancelar.Content = "Dejar este precio (Esc)";
            BtnAplicar.Content = "Usar este precio (Enter)";
        }
        _preciosService = new PreciosPresentacionService();

        Opened += OnOpened;

        // Sin mouse: ↑ ↓ (o ← →) recorren los precios y 1-9 eligen directo.
        AddHandler(KeyDownEvent, TeclaPrecios_KeyDown, RoutingStrategies.Tunnel);

        BtnCancelar.Click += (_, _) => Close(null);
        BtnAplicar.Click += OnAplicarClick;
    }

    private async void OnOpened(object? sender, EventArgs e)
    {
        // Nunca más alta que la pantalla (deja aire para la barra de título,
        // la misma reserva que AjustePantalla).
        var pantalla = Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (pantalla is not null)
        {
            var alto = pantalla.WorkingArea.Height / pantalla.Scaling;
            MaxHeight = Math.Max(420, alto - AjustePantalla.MargenVertical);
        }

        await CargarConfiguracionAsync();
    }

    private async Task CargarConfiguracionAsync()
    {
        try
        {
            TxtError.IsVisible = false;
            TxtError.Text = string.Empty;
            BtnAplicar.IsEnabled = false;

            TxtProducto.Text = _detalle.Producto.Nombre;
            TxtPresentacion.Text = _detalle.Producto.NombrePresentacion;
            TxtCantidad.Text = $"Cantidad actual: {_detalle.Cantidad:0.###}";

            var resultado = await _preciosService.ObtenerConfiguracionAsync(
                _detalle.Producto.IdPresentacion,
                _detalle.Cantidad,
                _idVenta);

            if (resultado.Res != 1 || resultado.Data is null)
            {
                MostrarError(
                    string.IsNullOrWhiteSpace(resultado.Msg)
                        ? "No fue posible obtener los precios disponibles."
                        : resultado.Msg);
                return;
            }

            var data = resultado.Data;

            if (!data.ConfiguracionValida)
            {
                MostrarError("La configuración de precios de esta presentación no es válida.");
                return;
            }

            if (data.TiposDisponibles is null || data.TiposDisponibles.Count == 0)
            {
                MostrarError("Esta presentación no tiene precios disponibles para venta.");
                return;
            }

            var predeterminado = string.IsNullOrWhiteSpace(data.TipoPrecioPredeterminado)
                ? "MENUDEO"
                : data.TipoPrecioPredeterminado.Trim();

            _opciones.Clear();

            foreach (var tipo in data.TiposDisponibles)
            {
                // Al agregar, ESPECIAL pide administrador en el servidor: no se ofrece.
                if (_soloLista && string.Equals(tipo.TipoPrecio, "ESPECIAL", StringComparison.OrdinalIgnoreCase))
                    continue;

                var esPredeterminado = string.Equals(tipo.TipoPrecio, predeterminado, StringComparison.OrdinalIgnoreCase);
                var esDeSucursal = string.Equals(tipo.Origen, "UNIDAD", StringComparison.OrdinalIgnoreCase);

                var detalle = (esPredeterminado, esDeSucursal) switch
                {
                    (true, true) => "Creado en esta sucursal · Entra con este precio",
                    (true, false) => "Entra con este precio en esta sucursal",
                    (false, true) => "Creado en esta sucursal",
                    _ => string.Empty
                };

                _opciones.Add(new OpcionPrecioViewModel
                {
                    TipoPrecio = tipo.TipoPrecio,
                    Precio = tipo.Precio,
                    EsDeSucursal = esDeSucursal,
                    Detalle = detalle,
                    IsSelected = string.Equals(
                        _detalle.TipoPrecioAplicado,
                        tipo.TipoPrecio,
                        StringComparison.OrdinalIgnoreCase)
                });
            }

            // Sin selección previa: el predeterminado de la sucursal (o MENUDEO).
            if (!_opciones.Any(x => x.IsSelected))
            {
                var inicial =
                    _opciones.FirstOrDefault(x => string.Equals(x.TipoPrecio, predeterminado, StringComparison.OrdinalIgnoreCase)) ??
                    _opciones.FirstOrDefault(x => string.Equals(x.TipoPrecio, "MENUDEO", StringComparison.OrdinalIgnoreCase));

                if (inicial is not null)
                    inicial.IsSelected = true;
            }

            ChkOtro.IsChecked = false;
            TxtPrecioOtro.Text = string.Empty;
            TxtPrecioOtro.IsEnabled = false;

            // Crear precios y dejar predeterminado solo si el servidor ya lo permite (SQL 160).
            CardNuevo.IsVisible = data.PuedeCrearPrecios && !_soloLista;
            CardPredeterminado.IsVisible = data.PuedeCrearPrecios && !_soloLista;
            CardOtro.IsVisible = !_soloLista;
            ChkNuevo.IsChecked = false;
            ActualizarCamposNuevo();

            ListaPrecios.ItemsSource = _opciones;
            BtnAplicar.IsEnabled = true;
            ActualizarPredeterminado();

            _cargada = true;
            AjustarAlContenido();
        }
        catch (Exception ex)
        {
            MostrarError($"No fue posible cargar los precios: {ex.Message}");
        }
    }

    private void PrecioRadioButton_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not RadioButton radioButton)
            return;

        var tipoPrecio = radioButton.Tag?.ToString();
        if (string.IsNullOrWhiteSpace(tipoPrecio))
            return;

        SeleccionarOpcion(tipoPrecio);
    }


    private void SeleccionarOpcion(string tipoPrecio)
    {
        ChkOtro.IsChecked = false;
        TxtPrecioOtro.IsEnabled = false;
        ChkNuevo.IsChecked = false;
        ActualizarCamposNuevo();

        foreach (var opcion in _opciones)
        {
            opcion.IsSelected = string.Equals(
                opcion.TipoPrecio,
                tipoPrecio,
                StringComparison.OrdinalIgnoreCase);
        }

        OcultarError();
        ActualizarPredeterminado();
    }


    private void TeclaPrecios_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!_cargada || _opciones.Count == 0 || e.KeyModifiers != KeyModifiers.None)
            return;

        // Escribiendo un precio («Otro» / precio nuevo): las teclas son del campo.
        if (FocusManager?.GetFocusedElement() is TextBox { IsEnabled: true })
            return;

        var actual = _opciones.FindIndex(o => o.IsSelected);
        int? destino = e.Key switch
        {
            Key.Down or Key.Right => actual < 0 ? 0 : Math.Min(actual + 1, _opciones.Count - 1),
            Key.Up or Key.Left => actual < 0 ? 0 : Math.Max(actual - 1, 0),
            >= Key.D1 and <= Key.D9 => e.Key - Key.D1,
            >= Key.NumPad1 and <= Key.NumPad9 => e.Key - Key.NumPad1,
            _ => null
        };

        if (destino is not { } indice)
            return;

        e.Handled = true;

        if (indice < _opciones.Count)
            SeleccionarOpcion(_opciones[indice].TipoPrecio);
    }

    private void ChkOtro_Click(object? sender, RoutedEventArgs e)
    {
        var otroSeleccionado = ChkOtro.IsChecked == true;
        TxtPrecioOtro.IsEnabled = otroSeleccionado;

        if (otroSeleccionado)
        {
            foreach (var opcion in _opciones)
                opcion.IsSelected = false;

            ChkNuevo.IsChecked = false;
            ActualizarCamposNuevo();
            TxtPrecioOtro.Focus();
        }

        OcultarError();
        ActualizarPredeterminado();
    }

    private void ChkNuevo_Click(object? sender, RoutedEventArgs e)
    {
        if (ChkNuevo.IsChecked == true)
        {
            foreach (var opcion in _opciones)
                opcion.IsSelected = false;

            ChkOtro.IsChecked = false;
            TxtPrecioOtro.IsEnabled = false;
        }

        ActualizarCamposNuevo();

        if (ChkNuevo.IsChecked == true)
            TxtNombreNuevo.Focus();

        OcultarError();
        ActualizarPredeterminado();
    }

    private void ActualizarCamposNuevo()
    {
        var activo = ChkNuevo.IsChecked == true;
        TxtNombreNuevo.IsEnabled = activo;
        TxtPrecioNuevo.IsEnabled = activo;
        CardNuevo.Classes.Set("seleccionada", activo);
        CardOtro.Classes.Set("seleccionada", ChkOtro.IsChecked == true);
    }

    /// <summary>"Otro" es solo para esta venta: no puede quedar predeterminado.</summary>
    private void ActualizarPredeterminado()
    {
        var esOtro = ChkOtro.IsChecked == true;

        CardOtro.Classes.Set("seleccionada", esOtro);
        ChkPredeterminado.IsEnabled = !esOtro;

        TxtNotaPredeterminado.Text = esOtro
            ? "El precio «Otro» es solo para esta venta; no cambia el precio de la sucursal."
            : "Así ya no hay que pedir la contraseña en cada venta. Se puede cambiar otra vez con autorización.";
    }

    /// <summary>Solo números y un punto decimal en los campos de precio.</summary>
    private void TxtPrecio_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_normalizandoPrecio || sender is not TextBox caja || caja.Text is null)
            return;

        var textoOriginal = caja.Text;
        var limpio = new System.Text.StringBuilder();
        var tienePunto = false;

        foreach (var caracter in textoOriginal)
        {
            if (char.IsDigit(caracter))
            {
                limpio.Append(caracter);
            }
            else if ((caracter == '.' || caracter == ',') && !tienePunto)
            {
                limpio.Append('.');
                tienePunto = true;
            }
        }

        var textoLimpio = limpio.ToString();
        if (!string.Equals(textoOriginal, textoLimpio, StringComparison.Ordinal))
        {
            _normalizandoPrecio = true;
            var posicion = caja.CaretIndex;
            caja.Text = textoLimpio;
            caja.CaretIndex = Math.Min(posicion, textoLimpio.Length);
            _normalizandoPrecio = false;
        }

        OcultarError();
    }

    private static bool LeerPrecio(string? texto, out decimal precio) =>
        decimal.TryParse(
            texto?.Trim(),
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out precio) &&
        precio > 0;

    private bool DejarPredeterminado =>
        CardPredeterminado.IsVisible && ChkPredeterminado.IsChecked == true;

    private void OnAplicarClick(object? sender, RoutedEventArgs e)
    {
        if (ChkOtro.IsChecked == true)
        {
            if (!LeerPrecio(TxtPrecioOtro.Text, out var precioOtro))
            {
                MostrarError("Ingresa un precio especial mayor que cero.");
                TxtPrecioOtro.Focus();
                return;
            }

            Close(new SeleccionPrecioResultado
            {
                TipoPrecio = "ESPECIAL",
                PrecioPersonalizado = precioOtro
            });
            return;
        }

        if (ChkNuevo.IsChecked == true)
        {
            var nombre = Regex.Replace(TxtNombreNuevo.Text ?? string.Empty, @"\s+", " ").Trim()
                .ToUpper(CultureInfo.GetCultureInfo("es-MX"));

            var motivo = MotivoNombreNoValido(nombre);

            if (motivo is not null)
            {
                MostrarError(motivo);
                TxtNombreNuevo.Focus();
                return;
            }

            if (!LeerPrecio(TxtPrecioNuevo.Text, out var precioNuevo))
            {
                MostrarError("Escribe el precio nuevo (mayor que cero).");
                TxtPrecioNuevo.Focus();
                return;
            }

            Close(new SeleccionPrecioResultado
            {
                TipoPrecio = nombre,
                PrecioPersonalizado = precioNuevo,
                CrearPrecioUnidad = true,
                Predeterminado = DejarPredeterminado
            });
            return;
        }

        var seleccion = _opciones.FirstOrDefault(x => x.IsSelected);

        if (seleccion is null)
        {
            MostrarError("Selecciona un tipo de precio.");
            return;
        }

        if (string.IsNullOrWhiteSpace(seleccion.TipoPrecio))
        {
            MostrarError("El tipo de precio seleccionado no es válido.");
            return;
        }

        Close(new SeleccionPrecioResultado
        {
            TipoPrecio = seleccion.TipoPrecio,
            PrecioPersonalizado = null,
            Predeterminado = CardPredeterminado.IsVisible ? DejarPredeterminado : null
        });
    }

    /// <summary>Mismas reglas que el servidor (_precios_unidad.php, máximo 20 letras); null = el nombre sirve.</summary>
    private string? MotivoNombreNoValido(string nombre)
    {
        if (nombre.Length == 0)
            return "Escribe el nombre del precio nuevo (por ejemplo: PRECIO FERIA).";

        if (nombre.Length < 2 || nombre.Length > 20)
            return "El nombre del precio debe tener de 2 a 20 letras.";

        if (!NombreValido.IsMatch(nombre))
            return "El nombre solo puede llevar letras, números, espacios, punto, guion o diagonal.";

        if (NombresReservados.Contains(nombre))
            return $"El nombre {nombre} ya lo usa el sistema. Elige otro nombre.";

        // Uno de la sucursal con el mismo nombre se actualiza; uno del catálogo no se puede repetir.
        if (_opciones.Any(o => !o.EsDeSucursal && string.Equals(o.TipoPrecio, nombre, StringComparison.OrdinalIgnoreCase)))
            return $"El precio {nombre} ya existe: elígelo de la lista o usa otro nombre.";

        return null;
    }

    private void MostrarError(string mensaje)
    {
        TxtError.Text = mensaje;
        TxtError.IsVisible = true;

        // Con la ventana ya fija, el aviso le quitaría espacio a la lista:
        // se vuelve a medir una sola vez para que quepa.
        if (_cargada)
            AjustarAlContenido();
    }

    /// <summary>
    /// Mide la ventana al contenido y después la deja de ese tamaño: así
    /// escribir el nombre o el precio no la vuelve a medir completa (en Mac y
    /// en cajas modestas se sentía lento al teclear). Como creció después de
    /// abrirse centrada, se sube si su parte de abajo quedó fuera de la pantalla.
    /// </summary>
    private void AjustarAlContenido()
    {
        SizeToContent = SizeToContent.Height;

        Dispatcher.UIThread.Post(() =>
        {
            SizeToContent = SizeToContent.Manual;

            var pantalla = Screens.ScreenFromWindow(this) ?? Screens.Primary;
            if (pantalla is null)
                return;

            var area = pantalla.WorkingArea;
            var altoMarco = FrameSize?.Height ?? ClientSize.Height + AjustePantalla.MargenVertical;
            var alto = (int)Math.Ceiling(altoMarco * pantalla.Scaling);

            var y = Math.Max(area.Y, Math.Min(Position.Y, area.Bottom - alto));
            if (y != Position.Y)
                Position = new PixelPoint(Position.X, y);
        }, DispatcherPriority.Background);
    }

    private void OcultarError()
    {
        // Se llama en cada tecla: si ya está oculto no se toca (evita
        // volver a medir la ventana al escribir).
        if (!TxtError.IsVisible)
            return;

        TxtError.IsVisible = false;
        TxtError.Text = string.Empty;
    }
}


public partial class OpcionPrecioViewModel : ObservableObject
{
    public string TipoPrecio { get; set; } = string.Empty;
    public decimal Precio { get; set; }

    /// <summary>Precio creado en esta sucursal (no viene del catálogo).</summary>
    public bool EsDeSucursal { get; set; }

    /// <summary>"Creado en esta sucursal", "Entra con este precio…".</summary>
    public string Detalle { get; set; } = string.Empty;

    public bool TieneDetalle => !string.IsNullOrEmpty(Detalle);

    [ObservableProperty]
    private bool _isSelected;

    public string TextoPrecio => $"${Precio:N2}";
}

public class SeleccionPrecioResultado
{
    public string? TipoPrecio { get; set; }

    // "Otro" (ESPECIAL) o el importe del precio nuevo.
    public decimal? PrecioPersonalizado { get; set; }

    /// <summary>true = crear (o cambiar el importe de) un precio de la sucursal con el nombre TipoPrecio.</summary>
    public bool CrearPrecioUnidad { get; set; }

    /// <summary>
    /// true/false = dejar (o no) este precio como predeterminado de la sucursal.
    /// null = no se pregunta (servidor sin SQL 160): el servidor decide.
    /// </summary>
    public bool? Predeterminado { get; set; }
}
