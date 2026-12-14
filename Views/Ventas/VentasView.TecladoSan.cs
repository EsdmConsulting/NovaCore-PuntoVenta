using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.ViewModels.Ventas;
using NovaCoreESDM.Views.Teclado;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Teclado estilo SAN (especificación Luis Fer, sección 6), activado por
/// equipo en Configuración. Sustituye la cadena F5–F12 de NovaCore:
///
///   F1 catálogo · F2 cantidad · F3 buscar producto · F4 precio
///   F5 cliente · F6 enviar a cobro (el «SALD. PEND.» de SAN) · F7 pedido
///   F10 cobrar (en la caja que solo vende, menú de caja)
///   F9 existencias por bodega · F11/F12 igual que siempre
///   ↑/↓ renglón activo · NumPad +/− piezas · Supr quita el renglón
///   Esc limpia la búsqueda; con la búsqueda vacía cancela la venta (confirma)
///
/// F8 (bandeja) y Shift+F10 (menú de caja) los atiende MainWindow.
/// </summary>
public partial class VentasView
{
    private bool _confirmandoCancelacionSan;


    /// <summary>Devuelve true si la tecla pertenece al teclado SAN (ya atendida).</summary>
    private bool ManejarTeclaSan(KeyEventArgs e)
    {
        if (e.Handled || DataContext is not VentasViewModel vm)
            return false;

        // Con Ctrl/Alt no es una tecla de captura (copiar, pegar, Alt+F4…).
        if ((e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0)
            return false;

        var buscador = this.FindControl<TextBox>("BuscadorProductosTextBox");
        var buscadorCliente = this.FindControl<TextBox>("BuscadorClienteTextBox");
        var catalogo = this.FindControl<ListBox>("CatalogoProductosListBox");
        var foco = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();

        switch (e.Key)
        {
            case Key.F1:
                e.Handled = true;
                if (catalogo is { IsVisible: true, ItemCount: > 0 })
                {
                    catalogo.Focus();
                    if (catalogo.SelectedIndex < 0)
                        catalogo.SelectedIndex = 0;
                }
                else
                {
                    Enfocar(buscador);
                }
                return true;

            case Key.F2:
                e.Handled = true;
                if (vm.RenglonActivo is { } renglonCantidad)
                    vm.EditarCantidadCommand.Execute(renglonCantidad);
                return true;

            case Key.F3:
                e.Handled = true;
                Enfocar(buscador);
                return true;

            case Key.F4:
                e.Handled = true;
                if (vm.RenglonActivo is { } renglonPrecio)
                    vm.CambiarPrecioCommand.Execute(renglonPrecio);
                return true;

            case Key.F5:
                e.Handled = true;
                Enfocar(buscadorCliente);
                return true;

            case Key.F6:
                // Como «SALD. PEND.» de SAN: la venta queda en espera y se
                // cobra en caja. En todas las cajas, también en la que cobra.
                e.Handled = true;
                if (vm.EnviarACobroCommand.CanExecute(null))
                    vm.EnviarACobroCommand.Execute(null);
                return true;

            case Key.F10 when !PosSession.CajaSoloVende && e.KeyModifiers == KeyModifiers.None:
                // Cobrar, igual que en NovaCore. En la caja que solo vende,
                // F10 abre el menú de caja (MainWindow).
                e.Handled = true;
                if (vm.CobrarCommand.CanExecute(null))
                    vm.CobrarCommand.Execute(null);
                return true;

            case Key.F7:
                e.Handled = true;
                if (vm.GuardarPedidoAnticipadoCommand.CanExecute(null))
                    vm.GuardarPedidoAnticipadoCommand.Execute(null);
                return true;

            case Key.F9:
                e.Handled = true;
                _ = MostrarExistenciasSanAsync(vm, catalogo);
                return true;

            case Key.F11:
                e.Handled = true;
                Enfocar(buscador);
                return true;

            case Key.F12:
                e.Handled = true;
                _ = vm.QuitarUltimoAgregadoAsync();
                return true;

            case Key.Delete:
                // En un campo con texto, Supr borra letras como siempre.
                if (foco is TextBox { Text.Length: > 0 })
                    return false;
                e.Handled = true;
                if (vm.RenglonActivo is { } renglonQuitar)
                    vm.EliminarProductoCommand.Execute(renglonQuitar);
                return true;

            case Key.Up:
            case Key.Down:
                // El catálogo, las sugerencias de cliente y la búsqueda con
                // texto conservan su propia navegación.
                if (foco is ListBox || foco is ListBoxItem)
                    return false;
                if (foco == buscadorCliente && vm.MostrarSugerenciasClientes)
                    return false;
                if (foco == buscador && !string.IsNullOrEmpty(buscador?.Text))
                    return false;
                if (!vm.MoverRenglonActivo(e.Key == Key.Down ? 1 : -1))
                    return false;
                e.Handled = true;
                return true;

            case Key.Add:
            case Key.Subtract:
                // Solo con la búsqueda vacía: así se puede escribir «+» o «−»
                // en un campo con texto.
                if (foco is TextBox { Text.Length: > 0 } || vm.RenglonActivo is not { } renglonPiezas)
                    return false;
                e.Handled = true;
                if (e.Key == Key.Add)
                    vm.IncrementarCantidadCommand.Execute(renglonPiezas);
                else
                    vm.DisminuirCantidadCommand.Execute(renglonPiezas);
                return true;

            case Key.Escape:
                if (buscador is { Text.Length: > 0 })
                {
                    e.Handled = true;
                    buscador.Text = string.Empty;
                    Enfocar(buscador);
                    return true;
                }
                if (buscadorCliente is { Text.Length: > 0 })
                {
                    e.Handled = true;
                    buscadorCliente.Text = string.Empty;
                    Enfocar(buscador);
                    return true;
                }
                if (vm.TieneProductos)
                {
                    e.Handled = true;
                    _ = ConfirmarCancelarVentaSanAsync(vm);
                    return true;
                }
                return false;
        }

        return false;
    }


    private static void Enfocar(TextBox? caja)
    {
        if (caja is null)
            return;

        Dispatcher.UIThread.Post(() =>
        {
            caja.Focus();
            caja.SelectAll();
        }, DispatcherPriority.Input);
    }


    // F9: si el foco está en el catálogo se consulta el producto marcado;
    // si no, el renglón activo del carrito.
    private async Task MostrarExistenciasSanAsync(VentasViewModel vm, ListBox? catalogo)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;

        int idPresentacion;
        string producto;
        string presentacion;

        if (catalogo is { IsKeyboardFocusWithin: true, SelectedItem: ProductoCatalogo marcado } &&
            marcado.PresentacionTarjeta is { } pres)
        {
            idPresentacion = pres.Id;
            producto = marcado.NombreComercial;
            presentacion = pres.NombrePresentacion;
        }
        else if (vm.RenglonActivo is { } renglon)
        {
            idPresentacion = renglon.Producto.IdPresentacion;
            producto = renglon.Producto.Nombre;
            presentacion = renglon.Producto.NombrePresentacion;
        }
        else
        {
            vm.MensajeError = "F9: agrega un producto o márcalo en el catálogo para ver sus existencias.";
            return;
        }

        await new ExistenciasWindow(idPresentacion, producto, presentacion).ShowDialog(owner);

        if (!(catalogo?.IsKeyboardFocusWithin ?? false))
            Enfocar(this.FindControl<TextBox>("BuscadorProductosTextBox"));
    }


    // Esc con la búsqueda vacía: cancelar la venta, siempre con confirmación
    // (el botón Cancelar de NovaCore no pregunta; con una sola tecla sí).
    private async Task ConfirmarCancelarVentaSanAsync(VentasViewModel vm)
    {
        if (_confirmandoCancelacionSan || TopLevel.GetTopLevel(this) is not Window owner)
            return;

        _confirmandoCancelacionSan = true;

        try
        {
            var confirmo = await new ConfirmarTeclaWindow(
                    "CANCELAR VENTA (ESC)",
                    "¿Cancelar la venta en curso?",
                    $"{vm.Carrito.Count} renglón(es) · ${vm.Total:N2}. Se quitan todos los productos de la venta.")
                .ShowDialog<bool>(owner);

            if (confirmo && vm.CancelarVentaCommand.CanExecute(null))
                await vm.CancelarVentaCommand.ExecuteAsync(null);
        }
        finally
        {
            _confirmandoCancelacionSan = false;
            Enfocar(this.FindControl<TextBox>("BuscadorProductosTextBox"));
        }
    }
}
