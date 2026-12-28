using System;
using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// A granel: el cliente pide «$50 de…». Calcula lo que equivale con el precio
/// del renglón. Por peso: kg (o g) = importe ÷ precio. Por pieza con
/// contenido (bolsa de 1 KG = 0.025 BULTO): el contenido se ajusta en
/// proporción para que el renglón cueste el importe pedido.
/// </summary>
public partial class VenderPorImporteWindow : Window
{
    private readonly bool _porPeso;
    private readonly bool _esGramos;
    private readonly decimal _precioUnitario;
    private readonly decimal _cantidad;
    private readonly decimal _factor;
    private readonly string _unidadBase;

    /// <summary>Resultado: el peso nuevo (por peso) o el contenido nuevo (por pieza).</summary>
    public decimal Resultado { get; private set; }


    public VenderPorImporteWindow() : this("", "", true, "KG", 1m, 1m, 1m, "") { }


    public VenderPorImporteWindow(
        string producto,
        string presentacion,
        bool porPeso,
        string unidadMedida,
        decimal precioUnitario,
        decimal cantidad,
        decimal factor,
        string unidadBase)
    {
        InitializeComponent();

        _porPeso = porPeso;
        _esGramos = unidadMedida.Trim().ToUpperInvariant() is "GRA" or "GR";
        _precioUnitario = precioUnitario;
        _cantidad = cantidad > 0m ? cantidad : 1m;
        _factor = factor > 0m ? factor : 1m;
        _unidadBase = unidadBase.Trim();

        TextoProducto.Text = $"{producto} — {presentacion}";
        TextoReferencia.Text = porPeso
            ? (_esGramos ? $"Precio por gramo: ${precioUnitario:N4}" : $"Precio por kg: ${precioUnitario:N2}")
            : $"{presentacion}: ${precioUnitario:N2} por {Contenido(_factor)}" +
              (_cantidad != 1m ? $" · {_cantidad:0.###} piezas" : string.Empty);

        Opened += (_, _) => Dispatcher.UIThread.Post(() => TxtImporte.Focus(), DispatcherPriority.Input);
    }


    private string Contenido(decimal valor) =>
        $"{valor.ToString("0.######", CultureInfo.InvariantCulture)} {_unidadBase}".Trim();


    private void Importe_TextChanged(object? sender, TextChangedEventArgs e) => Calcular();


    private void Rapido_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string valor })
        {
            TxtImporte.Text = valor;
            TxtImporte.CaretIndex = valor.Length;
            TxtImporte.Focus();
        }
    }


    private void Calcular()
    {
        Resultado = 0m;
        BtnAplicar.IsEnabled = false;
        TextoMensaje.IsVisible = false;
        TextoEquivale.Text = "—";

        var texto = (TxtImporte.Text ?? string.Empty).Replace("$", "").Replace(",", "").Trim();
        if (texto.Length == 0)
            return;

        if (!decimal.TryParse(texto, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var importe) ||
            importe <= 0m)
        {
            Mensaje("Escribe solo el monto, por ejemplo 50 o 35.50.");
            return;
        }

        if (_precioUnitario <= 0m)
        {
            Mensaje("Este producto no tiene precio: no se puede calcular.");
            return;
        }

        if (_porPeso)
        {
            var peso = _esGramos
                ? Math.Round(importe / _precioUnitario, 0, MidpointRounding.AwayFromZero)
                : Math.Round(importe / _precioUnitario, 3, MidpointRounding.AwayFromZero);

            if (peso <= 0m)
            {
                Mensaje("El importe es muy chico para este producto.");
                return;
            }

            Resultado = peso;
            TextoEquivale.Text = _esGramos
                ? $"{peso:0} g"
                : $"{peso.ToString("0.000", CultureInfo.InvariantCulture)} kg";
        }
        else
        {
            // Precio del renglón en proporción al contenido (igual que el servidor).
            var contenido = Math.Round(_factor * importe / (_precioUnitario * _cantidad), 6, MidpointRounding.AwayFromZero);

            if (contenido <= 0m)
            {
                Mensaje("El importe es muy chico para este producto.");
                return;
            }

            Resultado = contenido;
            TextoEquivale.Text = Contenido(contenido);
        }

        BtnAplicar.IsEnabled = true;
    }


    private void Mensaje(string texto)
    {
        TextoMensaje.Text = texto;
        TextoMensaje.IsVisible = true;
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Aplicar_Click(object? sender, RoutedEventArgs e)
    {
        if (Resultado > 0m)
            Close(true);
    }
}
