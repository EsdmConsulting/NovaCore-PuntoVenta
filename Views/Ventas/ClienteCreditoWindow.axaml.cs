using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using NovaCoreESDM.Models.Clientes;
using NovaCoreESDM.Services.Clientes;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Crédito sin cliente en la venta (p. ej. un ticket enviado por otra caja):
/// se busca y elige aquí sin salir del cobro. Llega escrito el nombre que
/// trae el ticket. Regresa true con <see cref="Cliente"/>.
/// </summary>
public partial class ClienteCreditoWindow : Window
{
    private readonly ClientesService _clientes = new();
    private int _version;

    public ClientePos? Cliente { get; private set; }

    // Constructor sin parámetros para el diseñador.
    public ClienteCreditoWindow() : this(null) { }

    public ClienteCreditoWindow(string? nombreTicket)
    {
        InitializeComponent();

        ListaClientes.SelectionChanged += (_, _) =>
            BotonAceptar.IsEnabled = ListaClientes.SelectedItem is ClientePos;

        var nombre = (nombreTicket ?? string.Empty).Trim();

        if (nombre.Length > 0)
            TextoAyuda.Text = $"El ticket dice «{nombre}». Confirma al cliente en la lista o búscalo por otro dato.";

        Opened += (_, _) =>
        {
            CajaBusqueda.Text = nombre;
            CajaBusqueda.CaretIndex = nombre.Length;
            CajaBusqueda.Focus();
        };
    }

    private void Busqueda_TextChanged(object? sender, TextChangedEventArgs e) =>
        _ = BuscarAsync((CajaBusqueda.Text ?? string.Empty).Trim());

    private async Task BuscarAsync(string texto)
    {
        var version = ++_version;

        if (texto.Length < 2)
        {
            ListaClientes.ItemsSource = null;
            ListaClientes.IsVisible = false;
            BotonAceptar.IsEnabled = false;
            TextoEstado.Text = "Escribe al menos 2 letras.";
            return;
        }

        await Task.Delay(250);

        if (version != _version)
            return;

        TextoEstado.Text = "Buscando…";

        var resultado = await _clientes.BuscarClientesAsync(texto);

        if (version != _version)
            return;

        if (resultado.Res != 1)
        {
            ListaClientes.ItemsSource = null;
            ListaClientes.IsVisible = false;
            TextoEstado.Text = resultado.Msg ?? "No fue posible buscar clientes.";
            return;
        }

        var lista = resultado.Data;

        ListaClientes.ItemsSource = lista;
        ListaClientes.IsVisible = lista.Count > 0;
        ListaClientes.SelectedIndex = lista.Count > 0 ? 0 : -1;

        TextoEstado.Text = lista.Count switch
        {
            0 => "No se encontró ningún cliente. Prueba con otra parte del nombre o el RFC.",
            1 => "1 cliente encontrado. Enter para usarlo.",
            _ => $"{lista.Count} clientes encontrados. Elige con ↑ ↓ y Enter."
        };
    }

    private void Aceptar()
    {
        if (ListaClientes.SelectedItem is not ClientePos cliente)
            return;

        Cliente = cliente;
        Close(true);
    }

    private void Aceptar_Click(object? sender, RoutedEventArgs e) => Aceptar();

    private void Lista_DoubleTapped(object? sender, TappedEventArgs e) => Aceptar();

    private void Cerrar_Click(object? sender, RoutedEventArgs e) => Close(false);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                e.Handled = true;
                Close(false);
                return;

            case Key.Enter:
                e.Handled = true;
                Aceptar();
                return;

            case Key.Down or Key.Up when ListaClientes.ItemCount > 0:
                e.Handled = true;
                var i = ListaClientes.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                ListaClientes.SelectedIndex = System.Math.Clamp(i, 0, ListaClientes.ItemCount - 1);
                ListaClientes.ScrollIntoView(ListaClientes.SelectedIndex);
                return;
        }

        base.OnKeyDown(e);
    }
}
