using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

namespace NovaCoreESDM.Views.Abonos;

/// <summary>«¿Estás seguro?» antes de registrar el abono (el cajero no puede cancelarlo después).</summary>
public partial class ConfirmarAbonoWindow : Window
{
    public ConfirmarAbonoWindow() : this(string.Empty, string.Empty, 0m, 0m, 0m, string.Empty, null) { }


    public ConfirmarAbonoWindow(string cliente, string forma, decimal monto, decimal saldoAnterior, decimal nuevoSaldo,
                                string notas, string? aviso)
    {
        AvaloniaXamlLoader.Load(this);

        this.FindControl<TextBlock>("TituloTextBlock")!.Text = $"¿Deseas abonar ${monto:N2}?";
        this.FindControl<TextBlock>("ClienteTextBlock")!.Text = cliente;
        this.FindControl<TextBlock>("FormaTextBlock")!.Text = forma;
        this.FindControl<TextBlock>("AnteriorTextBlock")!.Text = $"${saldoAnterior:N2}";
        this.FindControl<TextBlock>("MontoTextBlock")!.Text = $"−${monto:N2}";
        this.FindControl<TextBlock>("NuevoTextBlock")!.Text = $"${nuevoSaldo:N2}";
        this.FindControl<TextBlock>("NotasTextBlock")!.Text = notas;

        if (!string.IsNullOrWhiteSpace(aviso))
        {
            this.FindControl<TextBlock>("AvisoTextBlock")!.Text = aviso;
            this.FindControl<Border>("AvisoBorder")!.IsVisible = true;
        }

        Opened += (_, _) => this.FindControl<Button>("SiButton")!.Focus();
    }


    private void Si_Click(object? sender, RoutedEventArgs e) => Close(true);

    private void No_Click(object? sender, RoutedEventArgs e) => Close(false);
}
