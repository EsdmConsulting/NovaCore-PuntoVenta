using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.CobroTickets;

namespace NovaCoreESDM.Views.CobroTickets;

/// <summary>Qué decidió el cajero en la vista del ticket.</summary>
public enum AccionTicketEnviado
{
    Nada,
    Cobrar,
    CancelarVenta,
    Editar
}


/// <summary>
/// El ticket enviado, como si fuera el impreso: pase, datos, productos (se
/// desliza si es largo) y total. Abajo Cancelar venta o Cobrar; arriba ✕.
/// </summary>
public partial class TicketEnviadoWindow : Window
{
    public AccionTicketEnviado Accion { get; private set; } = AccionTicketEnviado.Nada;


    // Constructor sin parámetros para el diseñador.
    public TicketEnviadoWindow() : this(new TicketEnviado()) { }


    public TicketEnviadoWindow(TicketEnviado ticket)
    {
        AvaloniaXamlLoader.Load(this);

        DataContext = ticket;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
            else if (e.Key == Key.F2)
            {
                e.Handled = true;
                Accion = AccionTicketEnviado.Editar;
                Close();
            }
        };
    }


    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close();


    private void Cobrar_Click(object? sender, RoutedEventArgs e)
    {
        Accion = AccionTicketEnviado.Cobrar;
        Close();
    }


    private void Editar_Click(object? sender, RoutedEventArgs e)
    {
        Accion = AccionTicketEnviado.Editar;
        Close();
    }


    private void CancelarVenta_Click(object? sender, RoutedEventArgs e)
    {
        Accion = AccionTicketEnviado.CancelarVenta;
        Close();
    }
}
