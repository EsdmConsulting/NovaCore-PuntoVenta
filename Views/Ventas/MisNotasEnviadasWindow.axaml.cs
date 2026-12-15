using System.Linq;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;

using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Services.CobroTickets;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Notas que envió esta caja con F6 (o como pedido por anticipado) y que no
/// se han cobrado. «Editar» la regresa a esta caja para cambiarla; el
/// registro real lo hace la venta (VentasViewModel.EditarNotaEnviadaAsync).
/// </summary>
public partial class MisNotasEnviadasWindow : Window
{
    /// <summary>La nota que el cajero quiere editar (null = cerró sin elegir).</summary>
    public MiEnvio? NotaElegida { get; private set; }

    private readonly CobroTicketsService _servicio = new();
    private readonly ItemsControl _lista;
    private readonly TextBlock _estado;
    private readonly TextBlock _error;


    public MisNotasEnviadasWindow()
    {
        AvaloniaXamlLoader.Load(this);

        _lista = this.FindControl<ItemsControl>("ListaNotas")!;
        _estado = this.FindControl<TextBlock>("EstadoTextBlock")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;

        Opened += async (_, _) => await CargarAsync();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }


    private async Task CargarAsync()
    {
        try
        {
            await CargarInternoAsync();
        }
        catch (System.Exception ex)
        {
            // Nunca cerrar el punto de venta por esta lista: se avisa y ya.
            System.Console.WriteLine($"MIS NOTAS ENVIADAS: {ex}");
            _lista.ItemsSource = null;
            _estado.IsVisible = true;
            _estado.Text = "No fue posible mostrar tus notas enviadas. Presiona Actualizar o intenta de nuevo.";
            _error.Text = ex.Message;
        }
    }


    private async Task CargarInternoAsync()
    {
        _error.Text = string.Empty;
        _estado.Text = "Cargando…";
        _estado.IsVisible = true;
        _lista.ItemsSource = null;

        var respuesta = await _servicio.MisEnviosAsync();

        if (!respuesta.Ok)
        {
            _estado.Text = respuesta.Msg ?? "No fue posible consultar tus notas enviadas.";
            return;
        }

        // Primero las que se pueden editar (regresadas arriba), luego el resto.
        var notas = (respuesta.Data ?? new())
            .OrderByDescending(n => n.EsRegresada)
            .ThenByDescending(n => n.Editable)
            .ThenByDescending(n => n.FechaEnvio)
            .ToList();

        _lista.ItemsSource = notas;
        _estado.IsVisible = notas.Count == 0;
        _estado.Text = "No hay notas enviadas pendientes de cobro desde esta caja.";
    }


    private void Editar_Click(object? sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.Tag is not MiEnvio nota || !nota.Editable)
            return;

        NotaElegida = nota;
        Close();
    }


    private async void Actualizar_Click(object? sender, RoutedEventArgs e) => await CargarAsync();

    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close();
}
