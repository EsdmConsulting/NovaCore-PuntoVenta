using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Producto sin precio en la tienda (409 SIN_PRECIO): el cajero escribe el
/// precio de venta, sin clave. Importe mayor a 0, con 2 decimales.
/// </summary>
public partial class CapturarPrecioWindow : Window
{
    public decimal PrecioCapturado { get; private set; }

    private readonly decimal _maximo;
    private readonly TextBox _precioTextBox;
    private readonly TextBlock _errorTextBlock;
    private readonly Border _errorBorder;
    private readonly TextBlock _vistaPrevia;
    private readonly Border _marcoPrecio;


    // Constructor sin parámetros para el diseñador.
    public CapturarPrecioWindow() : this(string.Empty, string.Empty, null, ViewModels.Ventas.VentasViewModel.PrecioCapturadoMaximo) { }


    public CapturarPrecioWindow(
        string producto,
        string presentacion,
        string? errorAnterior,
        decimal maximo)
    {
        AvaloniaXamlLoader.Load(this);

        _maximo = maximo;

        _precioTextBox = this.FindControl<TextBox>("PrecioTextBox")!;
        _errorTextBlock = this.FindControl<TextBlock>("ErrorTextBlock")!;
        _errorBorder = this.FindControl<Border>("ErrorBorder")!;
        _vistaPrevia = this.FindControl<TextBlock>("VistaPreviaTextBlock")!;
        _marcoPrecio = this.FindControl<Border>("MarcoPrecio")!;

        this.FindControl<TextBlock>("TituloTextBlock")!.Text =
            string.IsNullOrWhiteSpace(presentacion)
                ? producto
                : $"{producto} · {presentacion}";

        if (!string.IsNullOrWhiteSpace(errorAnterior))
            MostrarError(errorAnterior);

        _precioTextBox.TextChanged += (_, _) =>
        {
            _errorBorder.IsVisible = false;
            ActualizarVistaPrevia();
        };

        Opened += (_, _) =>
        {
            _precioTextBox.Focus();
            _precioTextBox.SelectAll();
        };
    }


    private void MostrarError(string mensaje)
    {
        _errorTextBlock.Text = mensaje;
        _errorBorder.IsVisible = true;
        _marcoPrecio.BorderBrush = Avalonia.Media.Brush.Parse("#DC2626");
    }


    /// <summary>Mientras escribe: cómo quedará el precio (o el formato esperado).</summary>
    private void ActualizarVistaPrevia()
    {
        var texto = _precioTextBox.Text;

        if (string.IsNullOrWhiteSpace(texto))
        {
            _vistaPrevia.Text = "Ejemplos: 25 · 25.50 · 1,500";
            _vistaPrevia.Foreground = Avalonia.Media.Brush.Parse("#64748B");
            _marcoPrecio.BorderBrush = Avalonia.Media.Brush.Parse("#16A34A");
            return;
        }

        if (LeerPrecio(texto, out var precio) && precio > 0m && precio <= _maximo)
        {
            _vistaPrevia.Text = $"Se agrega a ${Math.Round(precio, 2, MidpointRounding.AwayFromZero):N2}";
            _vistaPrevia.Foreground = Avalonia.Media.Brush.Parse("#15803D");
            _marcoPrecio.BorderBrush = Avalonia.Media.Brush.Parse("#16A34A");
            return;
        }

        _vistaPrevia.Text = precio > _maximo
            ? $"El precio no puede ser mayor a ${_maximo:N2}."
            : "Escribe solo el número, con punto decimal (por ejemplo 25.50).";
        _vistaPrevia.Foreground = Avalonia.Media.Brush.Parse("#B45309");
        _marcoPrecio.BorderBrush = Avalonia.Media.Brush.Parse("#F59E0B");
    }


    /// <summary>
    /// Formato de México: punto decimal y coma de miles («1,500.50»). Una
    /// sola coma con 1 o 2 dígitos después («1,50») se toma como decimal.
    /// Cualquier otra cosa ambigua se rechaza.
    /// </summary>
    internal static bool LeerPrecio(string? entrada, out decimal precio)
    {
        precio = 0m;

        var texto = (entrada ?? string.Empty).Trim().Replace("$", string.Empty).Replace(" ", string.Empty);

        if (texto.Length == 0)
            return false;

        if (System.Text.RegularExpressions.Regex.IsMatch(texto, @"^\d{1,3}(,\d{3})+(\.\d+)?$"))
            texto = texto.Replace(",", string.Empty);
        else if (System.Text.RegularExpressions.Regex.IsMatch(texto, @"^\d+,\d{1,2}$"))
            texto = texto.Replace(',', '.');
        else if (!System.Text.RegularExpressions.Regex.IsMatch(texto, @"^\d*\.?\d+$|^\d+\.$"))
            return false;

        return decimal.TryParse(
            texto,
            NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture,
            out precio);
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) =>
        Close(false);


    private void Aceptar_Click(object? sender, RoutedEventArgs e)
    {
        // Queda guardado como precio de la tienda: no se adivina.
        if (!LeerPrecio(_precioTextBox.Text, out var precio))
        {
            MostrarError("Escribe el precio con punto decimal, por ejemplo 1500 o 1,500.50.");
            return;
        }

        if (precio <= 0m)
        {
            MostrarError("Escribe un precio mayor a 0.");
            return;
        }

        precio = Math.Round(precio, 2, MidpointRounding.AwayFromZero);

        if (precio <= 0m)
        {
            MostrarError("Escribe un precio mayor a 0.");
            return;
        }

        if (precio > _maximo)
        {
            MostrarError($"El precio no puede ser mayor a ${_maximo:N2}.");
            return;
        }

        PrecioCapturado = precio;

        Close(true);
    }
}
