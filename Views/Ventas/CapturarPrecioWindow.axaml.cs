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

        this.FindControl<TextBlock>("TituloTextBlock")!.Text =
            string.IsNullOrWhiteSpace(presentacion)
                ? $"Precio de venta de {producto}"
                : $"Precio de venta de {producto} ({presentacion})";

        if (!string.IsNullOrWhiteSpace(errorAnterior))
            MostrarError(errorAnterior);

        _precioTextBox.TextChanged += (_, _) => _errorTextBlock.IsVisible = false;

        Opened += (_, _) =>
        {
            _precioTextBox.Focus();
            _precioTextBox.SelectAll();
        };
    }


    private void MostrarError(string mensaje)
    {
        _errorTextBlock.Text = mensaje;
        _errorTextBlock.IsVisible = true;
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
