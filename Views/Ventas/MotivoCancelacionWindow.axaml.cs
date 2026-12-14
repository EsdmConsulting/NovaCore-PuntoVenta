using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// SQL 233 (homologación con SAN): por qué se quita un producto que no es el
/// último escaneado. Opciones 1-4 cierran al momento; «Otro» pide escribirlo.
/// Regresa true con <see cref="Clave"/> (y <see cref="Detalle"/> para OTRO).
/// </summary>
public partial class MotivoCancelacionWindow : Window
{
    public const string ClaveOtro = "OTRO";

    /// <summary>CORRECCION_ERROR, MERCANCIA_DANADA, CANCELACION_VENTA, PRECIO_ERRONEO u OTRO.</summary>
    public string? Clave { get; private set; }

    /// <summary>Solo con OTRO.</summary>
    public string? Detalle { get; private set; }


    // Constructor sin parámetros para el diseñador.
    public MotivoCancelacionWindow() : this("Quitar «Producto» de la venta") { }


    public MotivoCancelacionWindow(string accion)
    {
        InitializeComponent();

        TextoAccion.Text = accion;

        Opened += (_, _) => Focus();
    }


    private void Elegir(string clave)
    {
        if (clave == ClaveOtro)
        {
            BotonOtro.Classes.Set("elegido", true);
            PanelOtro.IsVisible = true;
            BotonAceptar.IsVisible = true;
            Actualizar();
            CajaDetalle.Focus();
            return;
        }

        Clave = clave;
        Detalle = null;
        Close(true);
    }


    private void Actualizar()
    {
        var valido = !string.IsNullOrWhiteSpace(CajaDetalle.Text);

        BotonAceptar.IsEnabled = valido;
        TextoAviso.IsVisible = !valido;
    }


    private void Motivo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string clave })
            Elegir(clave);
    }


    private void Detalle_TextChanged(object? sender, TextChangedEventArgs e) => Actualizar();


    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close(false);
            e.Handled = true;
            return;
        }

        // Escribiendo el motivo: los números son texto, Enter acepta.
        if (CajaDetalle.IsFocused)
        {
            if (e.Key == Key.Enter)
            {
                Aceptar_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
            return;
        }

        string? clave = e.Key switch
        {
            Key.D1 or Key.NumPad1 => "CORRECCION_ERROR",
            Key.D2 or Key.NumPad2 => "MERCANCIA_DANADA",
            Key.D3 or Key.NumPad3 => "CANCELACION_VENTA",
            Key.D4 or Key.NumPad4 => "PRECIO_ERRONEO",
            Key.D5 or Key.NumPad5 => ClaveOtro,
            _ => null
        };

        if (clave is not null)
        {
            Elegir(clave);
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }


    private void Aceptar_Click(object? sender, RoutedEventArgs e)
    {
        var texto = CajaDetalle.Text?.Trim();

        if (string.IsNullOrWhiteSpace(texto))
        {
            Actualizar();
            return;
        }

        Clave = ClaveOtro;
        Detalle = texto.Length > 200 ? texto[..200] : texto;
        Close(true);
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);
}
