using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using System.Threading.Tasks;

namespace NovaCoreESDM.Views.Ventas;

public partial class VentaFinalizadaWindow : Window
{
    // Constructor sin parámetros para el diseñador.
    public VentaFinalizadaWindow() : this(string.Empty) { }

    public VentaFinalizadaWindow(string folioTicket, decimal recibido = 0m, decimal cambio = 0m)
    {
        InitializeComponent();

        FolioTicketTextBlock.Text = folioTicket;

        // Pagó en efectivo: el cambio a devolver se ve en grande.
        if (recibido > 0m)
        {
            CambioBorder.IsVisible = true;
            CambioTextBlock.Text = $"${cambio:N2}";
            RecibidoTextBlock.Text = cambio > 0m
                ? $"Recibido ${recibido:N2} en efectivo"
                : $"Recibido ${recibido:N2} en efectivo · pago exacto, sin cambio";
            Height += 120;
        }
    }

    private void Aceptar_Click(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private async void CopiarFolioButton_Click(object? sender, RoutedEventArgs e)
    {
        var textoFolio = FolioTicketTextBlock.Text;

        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;

        if (!string.IsNullOrWhiteSpace(textoFolio) && clipboard != null)
        {
            await clipboard.SetTextAsync(textoFolio);

            if (sender is Button botonCopiar)
            {
                botonCopiar.Content = "¡Copiado!";
                await Task.Delay(2000); 
                botonCopiar.Content = "Copiar";
            }
        }
    }
}