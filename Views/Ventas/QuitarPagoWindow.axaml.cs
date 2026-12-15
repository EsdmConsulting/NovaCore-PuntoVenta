using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Motivo para quitar un pago registrado por error (SQL 254). Regresa true
/// con <see cref="Motivo"/>. 1-2 cierran al momento; 3 pide escribirlo.
/// </summary>
public partial class QuitarPagoWindow : Window
{
    public string Motivo { get; private set; } = string.Empty;

    // Constructor sin parámetros para el diseñador.
    public QuitarPagoWindow() : this("Efectivo $200.00") { }

    public QuitarPagoWindow(string pago)
    {
        InitializeComponent();
        TextoPago.Text = pago;
        Opened += (_, _) => Focus();
    }

    private void Elegir(string motivo)
    {
        if (motivo == "OTRO")
        {
            PanelOtro.IsVisible = true;
            CajaDetalle.Focus();
            return;
        }

        Motivo = motivo;
        Close(true);
    }

    private void Motivo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string motivo })
            Elegir(motivo);
    }

    private void Detalle_TextChanged(object? sender, TextChangedEventArgs e) =>
        BotonAceptar.IsEnabled = (CajaDetalle.Text ?? string.Empty).Trim().Length >= 3;

    private void Aceptar_Click(object? sender, RoutedEventArgs e)
    {
        var texto = (CajaDetalle.Text ?? string.Empty).Trim();

        if (texto.Length < 3)
            return;

        Motivo = texto;
        Close(true);
    }

    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close(false);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close(false);
            return;
        }

        if (CajaDetalle.IsFocused)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Aceptar_Click(this, new RoutedEventArgs());
                return;
            }

            base.OnKeyDown(e);
            return;
        }

        var motivo = e.Key switch
        {
            Key.D1 or Key.NumPad1 => "Forma de pago equivocada",
            Key.D2 or Key.NumPad2 => "Importe equivocado",
            Key.D3 or Key.NumPad3 => "OTRO",
            _ => null
        };

        if (motivo is not null)
        {
            e.Handled = true;
            Elegir(motivo);
            return;
        }

        base.OnKeyDown(e);
    }
}
