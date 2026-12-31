using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Documentos;

/// <summary>Cancelar un cobro de documento del turno: motivo + supervisor. Enter = cancelar, Esc = regresar.</summary>
public partial class CancelarCobroDocumentoWindow : Window
{
    public string Motivo { get; private set; } = string.Empty;
    public string Usuario { get; private set; } = string.Empty;
    public string Password { get; private set; } = string.Empty;

    public CancelarCobroDocumentoWindow() : this(string.Empty) { }

    public CancelarCobroDocumentoWindow(string datos)
    {
        InitializeComponent();
        DatosTextBlock.Text = datos;
        Opened += (_, _) => MotivoTextBox.Focus();
    }

    private void Si_Click(object? sender, RoutedEventArgs e) => Intentar();

    private void No_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Intentar()
    {
        var motivo = MotivoTextBox.Text?.Trim() ?? string.Empty;
        var usuario = UsuarioTextBox.Text?.Trim() ?? string.Empty;
        var password = PasswordTextBox.Text ?? string.Empty;

        if (motivo.Length < 5)
        {
            Error("Escribe el motivo de la cancelación.");
            MotivoTextBox.Focus();
            return;
        }

        if (usuario.Length == 0 || password.Length == 0)
        {
            Error("Escribe el usuario y la contraseña del supervisor.");
            (usuario.Length == 0 ? UsuarioTextBox : PasswordTextBox).Focus();
            return;
        }

        Motivo = motivo;
        Usuario = usuario;
        Password = password;
        Close(true);
    }

    private void Error(string texto)
    {
        ErrorTextBlock.Text = texto;
        ErrorTextBlock.IsVisible = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Close(false); return; }
        if (e.Key == Key.Enter) { e.Handled = true; Intentar(); return; }
        base.OnKeyDown(e);
    }
}
