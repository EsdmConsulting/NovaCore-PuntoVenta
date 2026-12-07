using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.CobroTickets;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>Caja que solo vende: elegir la caja de la sucursal donde paga el cliente.</summary>
public partial class EnviarCobroWindow : Window
{
    public CajaCobro? CajaElegida { get; private set; }

    private readonly ListBox _lista;
    private readonly Button _enviar;
    private readonly TextBlock _textoEnviar;


    // Constructor sin parámetros para el diseñador.
    public EnviarCobroWindow() : this(new List<CajaCobro>(), 0m) { }


    public EnviarCobroWindow(IReadOnlyList<CajaCobro> cajas, decimal total, int productos = 0)
    {
        AvaloniaXamlLoader.Load(this);

        _lista = this.FindControl<ListBox>("CajasListBox")!;
        _enviar = this.FindControl<Button>("EnviarButton")!;
        _textoEnviar = this.FindControl<TextBlock>("EnviarTextBlock")!;

        this.FindControl<TextBlock>("TotalTextBlock")!.Text = $"${total:N2}";

        this.FindControl<TextBlock>("DetalleTextBlock")!.Text =
            (productos switch
            {
                0 => string.Empty,
                1 => "1 producto · ",
                _ => $"{productos} productos · "
            }) +
            (cajas.Count == 1 ? "1 caja con turno abierto" : $"{cajas.Count} cajas con turno abierto");

        // La que tiene menos fila se sugiere y queda marcada.
        var sugerida = cajas.OrderBy(c => c.Pendientes).FirstOrDefault();

        foreach (var caja in cajas)
            caja.EsSugerida = cajas.Count > 1 && ReferenceEquals(caja, sugerida);

        _lista.ItemsSource = cajas;
        _lista.SelectedItem = sugerida;
        ActualizarBoton();

        _lista.SelectionChanged += (_, _) => ActualizarBoton();
        _lista.DoubleTapped += (_, _) => Enviar();

        Opened += (_, _) => _lista.Focus();
    }


    private void ActualizarBoton()
    {
        var caja = _lista.SelectedItem as CajaCobro;

        _enviar.IsEnabled = caja is not null;
        _textoEnviar.Text = caja is null
            ? "Elige una caja"
            : $"Enviar a {caja.Codigo} e imprimir pase";
    }


    private void Enviar()
    {
        if (_lista.SelectedItem is not CajaCobro caja)
            return;

        CajaElegida = caja;
        Close(true);
    }


    private void Enviar_Click(object? sender, RoutedEventArgs e) => Enviar();

    private void Cancelar_Click(object? sender, RoutedEventArgs e) => Close(false);
}
