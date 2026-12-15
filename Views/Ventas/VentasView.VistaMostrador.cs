using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using NovaCoreESDM.ViewModels.Ventas;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Teclas de la vista mostrador (con cualquier teclado, NovaCore o SAN):
///   F1  alterna entre la tabla del ticket y el catálogo
///   Esc con el catálogo abierto por F1 (y sin búsqueda) regresa a la tabla
///   ↑/↓ mueven el renglón activo mientras se ve la tabla
/// </summary>
public partial class VentasView
{
    /// <summary>Devuelve true si la tecla ya se atendió.</summary>
    private bool ManejarTeclaMostrador(KeyEventArgs e)
    {
        if (e.Handled ||
            DataContext is not VentasViewModel vm ||
            !vm.VistaMostrador ||
            !vm.TieneProductos ||
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift)) != 0)
            return false;

        var buscador = this.FindControl<TextBox>("BuscadorProductosTextBox");
        var buscadorCliente = this.FindControl<TextBox>("BuscadorClienteTextBox");
        var catalogo = this.FindControl<ListBox>("CatalogoProductosListBox");
        var foco = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var sinBusqueda = string.IsNullOrWhiteSpace(vm.TextoBusqueda);

        switch (e.Key)
        {
            case Key.F1 when sinBusqueda:
                e.Handled = true;
                vm.AlternarCatalogoMostrador();

                Dispatcher.UIThread.Post(() =>
                {
                    if (vm.CatalogoForzadoMostrador && catalogo is { ItemCount: > 0 })
                    {
                        catalogo.Focus();
                        if (catalogo.SelectedIndex < 0)
                            catalogo.SelectedIndex = 0;
                    }
                    else
                    {
                        buscador?.Focus();
                    }
                }, DispatcherPriority.Input);
                return true;

            case Key.Escape when vm.CatalogoForzadoMostrador && sinBusqueda:
                e.Handled = true;
                vm.CatalogoForzadoMostrador = false;
                Dispatcher.UIThread.Post(() => buscador?.Focus(), DispatcherPriority.Input);
                return true;

            case Key.Up:
            case Key.Down:
                if (!vm.MostrarTicketMostrador)
                    return false;
                if (foco is ListBox or ListBoxItem)
                    return false;
                if (foco == buscadorCliente && vm.MostrarSugerenciasClientes)
                    return false;
                if (!vm.MoverRenglonActivo(e.Key == Key.Down ? 1 : -1))
                    return false;
                e.Handled = true;
                return true;
        }

        return false;
    }
}
