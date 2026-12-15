using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.CobroTickets;

/// <summary>
/// Confirma que la nota enviada regresa a la caja que la envió para
/// editarla. El pase impreso deja de servir; el motivo es opcional.
/// </summary>
public partial class RegresarNotaWindow : Window
{
    /// <summary>Lo que escribió el cajero (vacío si no escribió nada).</summary>
    public string Motivo { get; private set; } = string.Empty;

    private readonly TextBox _motivo;


    // Constructor sin parámetros para el diseñador.
    public RegresarNotaWindow() : this(string.Empty, string.Empty, string.Empty) { }


    public RegresarNotaWindow(string titulo, string explicacion, string textoBoton)
    {
        AvaloniaXamlLoader.Load(this);

        _motivo = this.FindControl<TextBox>("MotivoTextBox")!;
        this.FindControl<TextBlock>("TituloTextBlock")!.Text = titulo;
        this.FindControl<TextBlock>("ExplicacionTextBlock")!.Text = explicacion;

        if (!string.IsNullOrWhiteSpace(textoBoton))
            this.FindControl<Button>("AceptarButton")!.Content = textoBoton;

        Opened += (_, _) => _motivo.Focus();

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
                Aceptar();
            }
        };
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Aceptar_Click(object? sender, RoutedEventArgs e) => Aceptar();

    private void Aceptar()
    {
        Motivo = (_motivo.Text ?? string.Empty).Trim();
        Close(true);
    }
}
