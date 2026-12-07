using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Cuánto contiene este renglón (Caja, Bulto…): solo para esta venta, sin
/// contraseña. Muestra cuánto quedaría el precio (en proporción).
/// </summary>
public partial class CambiarContenidoWindow : Window
{
    public decimal ContenidoSeleccionado { get; private set; }

    private readonly decimal _contenidoActual;
    private readonly decimal _contenidoCatalogo;
    private readonly decimal _precioActual;
    private readonly string _unidad;

    private readonly TextBox _contenidoTextBox;
    private readonly TextBlock _precioTextBlock;
    private readonly TextBlock _errorTextBlock;


    // Constructor sin parámetros para el diseñador.
    public CambiarContenidoWindow() : this(string.Empty, string.Empty, 1m, 1m, string.Empty, 0m) { }


    public CambiarContenidoWindow(
        string producto,
        string presentacion,
        decimal contenidoActual,
        decimal contenidoCatalogo,
        string unidad,
        decimal precioActual)
    {
        AvaloniaXamlLoader.Load(this);

        _contenidoActual = contenidoActual > 0m ? contenidoActual : 1m;
        _contenidoCatalogo = contenidoCatalogo > 0m ? contenidoCatalogo : _contenidoActual;
        _precioActual = precioActual;
        _unidad = unidad;

        _contenidoTextBox = this.FindControl<TextBox>("ContenidoTextBox")!;
        _precioTextBlock = this.FindControl<TextBlock>("PrecioTextBlock")!;
        _errorTextBlock = this.FindControl<TextBlock>("ErrorTextBlock")!;

        this.FindControl<TextBlock>("ProductoTextBlock")!.Text = producto;
        this.FindControl<TextBlock>("UnidadTextBlock")!.Text = unidad;
        this.FindControl<TextBlock>("DescripcionTextBlock")!.Text =
            $"¿Cuánto trae esta {presentacion.ToLower(CultureInfo.CurrentCulture)}? " +
            $"En catálogo: {Formato(_contenidoCatalogo)} {unidad}".TrimEnd();

        this.FindControl<Button>("CatalogoButton")!.IsVisible =
            _contenidoActual != _contenidoCatalogo;

        _contenidoTextBox.Text = Formato(_contenidoActual);
        _contenidoTextBox.TextChanged += (_, _) => ActualizarPrecio();

        ActualizarPrecio();

        Opened += (_, _) =>
        {
            _contenidoTextBox.Focus();
            _contenidoTextBox.SelectAll();
        };
    }


    private static string Formato(decimal valor) =>
        valor.ToString("0.###", CultureInfo.CurrentCulture);


    private bool Leer(out decimal valor) =>
        decimal.TryParse(
            _contenidoTextBox.Text?.Trim(),
            NumberStyles.Number,
            CultureInfo.CurrentCulture,
            out valor) &&
        valor > 0m &&
        valor <= 1_000_000m;


    private void ActualizarPrecio()
    {
        _errorTextBlock.IsVisible = false;

        if (!Leer(out var valor) || _precioActual <= 0m)
        {
            _precioTextBlock.Text = string.Empty;
            return;
        }

        var precio = Math.Round(
            _precioActual / _contenidoActual * valor,
            2,
            MidpointRounding.AwayFromZero);

        _precioTextBlock.Text = $"Precio con {Formato(valor)} {_unidad}: ${precio:N2} c/u".Replace("  ", " ");
    }


    private void Catalogo_Click(object? sender, RoutedEventArgs e)
    {
        _contenidoTextBox.Text = Formato(_contenidoCatalogo);
        _contenidoTextBox.Focus();
        _contenidoTextBox.SelectAll();
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) =>
        Close(false);


    private void Aceptar_Click(object? sender, RoutedEventArgs e)
    {
        if (!Leer(out var valor))
        {
            _errorTextBlock.Text = "Escribe un contenido mayor a 0.";
            _errorTextBlock.IsVisible = true;
            return;
        }

        ContenidoSeleccionado = valor;

        Close(true);
    }
}
