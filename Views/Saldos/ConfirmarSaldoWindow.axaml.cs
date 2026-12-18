using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Saldos;

/// <summary>«¿Estás seguro?» de un movimiento de saldo. Enter = sí, Esc = no.</summary>
public partial class ConfirmarSaldoWindow : Window
{
    public ConfirmarSaldoWindow() : this("¿Registrar?", string.Empty, null) { }

    public ConfirmarSaldoWindow(string titulo, string renglones, string? aviso)
    {
        InitializeComponent();
        TituloTextBlock.Text = titulo;
        RenglonesTextBlock.Text = renglones;
        AvisoBorder.IsVisible = !string.IsNullOrWhiteSpace(aviso);
        AvisoTextBlock.Text = aviso;
        Opened += (_, _) => SiButton.Focus();
    }

    private void Si_Click(object? sender, RoutedEventArgs e) => Close(true);

    private void No_Click(object? sender, RoutedEventArgs e) => Close(false);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(false); return; }
        if (e.Key == Key.Enter) { e.Handled = true; Close(true); return; }
        base.OnKeyDown(e);
    }
}
