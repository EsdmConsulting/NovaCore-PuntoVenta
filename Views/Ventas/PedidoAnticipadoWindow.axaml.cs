using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// F7: datos para guardar la venta como pedido por anticipado. La referencia
/// del cliente es obligatoria (nombre, teléfono o nota).
/// </summary>
public partial class PedidoAnticipadoWindow : Window
{
    public string Referencia { get; private set; } = string.Empty;
    public string Telefono { get; private set; } = string.Empty;
    public string Nota { get; private set; } = string.Empty;

    private readonly TextBox _referencia;
    private readonly TextBox _telefono;
    private readonly TextBox _nota;
    private readonly TextBlock _error;


    // Constructor sin parámetros para el diseñador.
    public PedidoAnticipadoWindow() : this(string.Empty, string.Empty) { }


    public PedidoAnticipadoWindow(string referenciaSugerida, string resumen)
    {
        AvaloniaXamlLoader.Load(this);

        _referencia = this.FindControl<TextBox>("ReferenciaTextBox")!;
        _telefono = this.FindControl<TextBox>("TelefonoTextBox")!;
        _nota = this.FindControl<TextBox>("NotaTextBox")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;
        this.FindControl<TextBlock>("ResumenTextBlock")!.Text = resumen;

        _referencia.Text = referenciaSugerida;
        _referencia.TextChanged += (_, _) => _error.IsVisible = false;

        Opened += (_, _) =>
        {
            _referencia.Focus();
            _referencia.SelectAll();
        };

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close(false);
            }
            else if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Guardar();
            }
        };
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Guardar_Click(object? sender, RoutedEventArgs e) => Guardar();


    private void Guardar()
    {
        var referencia = (_referencia.Text ?? string.Empty).Trim();

        if (referencia.Length < 3)
        {
            _error.IsVisible = true;
            _referencia.Focus();
            return;
        }

        Referencia = referencia;
        Telefono = (_telefono.Text ?? string.Empty).Trim();
        Nota = (_nota.Text ?? string.Empty).Trim();
        Close(true);
    }
}
