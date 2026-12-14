using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.Teclado;

/// <summary>
/// Confirmación corta para el teclado estilo SAN (p. ej. Esc = cancelar la
/// venta): Enter o S confirma, Esc o N regresa. Devuelve true si confirmó.
/// </summary>
public partial class ConfirmarTeclaWindow : Window
{
    public ConfirmarTeclaWindow() : this("CONFIRMAR", "¿Continuar?", string.Empty) { }


    public ConfirmarTeclaWindow(string titulo, string mensaje, string detalle)
    {
        AvaloniaXamlLoader.Load(this);

        this.FindControl<TextBlock>("TituloTextBlock")!.Text = titulo;
        this.FindControl<TextBlock>("MensajeTextBlock")!.Text = mensaje;

        var detalleTexto = this.FindControl<TextBlock>("DetalleTextBlock")!;
        detalleTexto.Text = detalle;
        detalleTexto.IsVisible = !string.IsNullOrWhiteSpace(detalle);

        var si = this.FindControl<Button>("SiButton")!;
        var no = this.FindControl<Button>("NoButton")!;
        si.Click += (_, _) => Close(true);
        no.Click += (_, _) => Close(false);

        Opened += (_, _) => si.Focus();

        KeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Enter or Key.S:
                    e.Handled = true;
                    Close(true);
                    break;

                case Key.Escape or Key.N:
                    e.Handled = true;
                    Close(false);
                    break;
            }
        };
    }
}
