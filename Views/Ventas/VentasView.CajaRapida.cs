using System;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.ViewModels.Ventas;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Teclas de la Caja rápida (con cualquier teclado, NovaCore o SAN):
///   ↑ / ↓   recorren el carrito
///   ← / →   quitan o agregan una pieza (0.1 kg) al renglón activo
///   F2      cantidad del renglón activo
///   Supr/⌫  con el buscador vacío quitan el renglón (sin motivo ni contraseña)
///   Enter   con el buscador vacío: cobrar
///   F9      buscar cliente (muestra la tarjeta del cliente)
///   Esc     borra la búsqueda; sin búsqueda, cancela la venta (pregunta)
/// Lo demás (F6, F10, F12…) sigue igual que en la venta normal.
/// </summary>
public partial class VentasView
{
    /// <summary>Devuelve true si la tecla ya se atendió.</summary>
    private bool ManejarTeclaCajaRapida(KeyEventArgs e)
    {
        if (e.Handled ||
            DataContext is not VentasViewModel vm ||
            !vm.ModoCajaRapida ||
            (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Alt)) != 0)
            return false;

        var buscador = this.FindControl<TextBox>("BuscadorProductosTextBox");
        var buscadorCliente = this.FindControl<TextBox>("BuscadorClienteTextBox");
        var foco = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement();
        var enLista = foco is ListBox or ListBoxItem;
        var enCliente = foco == buscadorCliente;
        var buscadorVacio = string.IsNullOrWhiteSpace(buscador?.Text);
        var sinModificador = e.KeyModifiers == KeyModifiers.None;

        // Resultados de la búsqueda (lista): se eligen sin salir del buscador.
        if (vm.MostrarResultadosCajaRapida && !enCliente && sinModificador && ManejarTeclaResultados(e, vm, buscador))
            return true;

        switch (e.Key)
        {
            case Key.Up:
            case Key.Down:
                if (!sinModificador || enLista || !vm.MostrarTicketMostrador)
                    return false;
                if (enCliente && vm.MostrarSugerenciasClientes)
                    return false;
                if (!vm.MoverRenglonActivo(e.Key == Key.Down ? 1 : -1))
                    return false;
                e.Handled = true;
                return true;

            case Key.Left:
            case Key.Right:
                // En un campo con texto las flechas mueven el cursor.
                if (!sinModificador || enLista || enCliente || !buscadorVacio || !vm.MostrarTicketMostrador)
                    return false;
                if (vm.RenglonActivo is null)
                    return false;
                e.Handled = true;
                _ = vm.AjustarRenglonActivoAsync(e.Key == Key.Right ? 1 : -1);
                return true;

            case Key.F2:
                e.Handled = true;
                if (vm.RenglonActivo is { } renglonCantidad)
                    vm.EditarCantidadCommand.Execute(renglonCantidad);
                return true;

            case Key.Delete:
            case Key.Back:
                // Escribiendo: Supr y ⌫ borran letras como siempre.
                if (foco is TextBox { Text.Length: > 0 })
                {
                    if (e.Key == Key.Back)
                        _ultimoBorradoTexto = DateTime.UtcNow;
                    return false;
                }

                // En el buscador del cliente (vacío) no se quitan productos.
                if (enCliente)
                    return false;

                e.Handled = true;

                // Si se dejó presionada ⌫ borrando el texto, al quedar vacío
                // no se siguen quitando productos: hay que soltarla y volver a
                // presionarla. Tampoco se quitan varios renglones de un jalón.
                var ahora = DateTime.UtcNow;
                if ((ahora - _ultimoBorradoTexto).TotalMilliseconds < 600 ||
                    (ahora - _ultimoRenglonQuitado).TotalMilliseconds < 450)
                {
                    if (e.Key == Key.Back)
                        _ultimoBorradoTexto = ahora;
                    return true;
                }

                if (vm.RenglonActivo is { } renglonQuitar)
                {
                    _ultimoRenglonQuitado = ahora;
                    vm.EliminarProductoCommand.Execute(renglonQuitar);
                }
                return true;

            case Key.Enter when sinModificador && !enLista && !enCliente && buscadorVacio:
                e.Handled = true;
                if (vm.TieneProductos && vm.CobrarCommand.CanExecute(null))
                    vm.CobrarCommand.Execute(null);
                return true;

            case Key.F9:
                e.Handled = true;
                if (vm.ClienteVisibleCajaRapida)
                    EnfocarClienteCajaRapida();
                else
                    vm.ClienteVisibleCajaRapida = true;
                return true;

            case Key.Escape when sinModificador:
                if (buscador is { Text.Length: > 0 })
                {
                    e.Handled = true;
                    buscador.Text = string.Empty;
                    Enfocar(buscador);
                    return true;
                }
                if (enCliente || vm.ClienteVisibleCajaRapida)
                {
                    e.Handled = true;
                    if (buscadorCliente is { Text.Length: > 0 } && vm.ClientePosSeleccionado is null)
                        buscadorCliente.Text = string.Empty;
                    vm.ClienteVisibleCajaRapida = false;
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


    private DateTime _ultimoBorradoTexto = DateTime.MinValue;
    private DateTime _ultimoRenglonQuitado = DateTime.MinValue;


    /// <summary>true = el cajero ya movió la selección con ↑↓ en esta búsqueda.</summary>
    private bool _resultadoElegidoConFlechas;


    private bool ManejarTeclaResultados(KeyEventArgs e, VentasViewModel vm, TextBox? buscador)
    {
        var lista = this.FindControl<ListBox>("ResultadosCajaRapidaListBox");

        if (lista is null)
            return false;

        switch (e.Key)
        {
            case Key.Down:
            case Key.Up:
            case Key.PageDown:
            case Key.PageUp:
            {
                if (lista.ItemCount == 0)
                    return false;

                var paso = e.Key switch
                {
                    Key.Down => 1,
                    Key.Up => -1,
                    Key.PageDown => 8,
                    _ => -8
                };

                var indice = lista.SelectedIndex < 0
                    ? (paso > 0 ? 0 : lista.ItemCount - 1)
                    : System.Math.Clamp(lista.SelectedIndex + paso, 0, lista.ItemCount - 1);

                lista.SelectedIndex = indice;
                lista.ScrollIntoView(indice);
                _resultadoElegidoConFlechas = true;

                // El cursor se queda en el buscador para seguir escribiendo.
                if (buscador is not null && !buscador.IsFocused)
                    buscador.Focus();

                e.Handled = true;
                return true;
            }

            case Key.Enter:
            {
                var texto = buscador?.Text?.Trim();

                if (string.IsNullOrWhiteSpace(texto))
                    return false;

                e.Handled = true;

                if (_resultadoElegidoConFlechas && lista.SelectedItem is ProductoCatalogo elegido)
                {
                    _ = AgregarResultadoAsync(vm, elegido);
                    return true;
                }

                _ = BuscarYAgregarAsync(vm, texto);
                return true;
            }
        }

        return false;
    }


    /// <summary>
    /// Enter con texto: primero como código (barras, clave…); si no es un
    /// código y solo hay un resultado, se agrega ese.
    /// </summary>
    private async System.Threading.Tasks.Task BuscarYAgregarAsync(VentasViewModel vm, string texto)
    {
        await ProcesarCodigoBarrasEscaneadoAsync(texto);

        if (vm.ModoCajaRapida &&
            string.Equals(vm.TextoBusqueda?.Trim(), texto, System.StringComparison.Ordinal) &&
            vm.Productos.Count == 1)
        {
            await AgregarResultadoAsync(vm, vm.Productos[0]);
        }
    }


    private async System.Threading.Tasks.Task AgregarResultadoAsync(VentasViewModel vm, ProductoCatalogo producto)
    {
        LimpiarBuscadorTrasAgregar(vm);
        _resultadoElegidoConFlechas = false;
        await vm.AgregarResultadoCajaRapidaAsync(producto);
    }


    private void ResultadosCajaRapidaListBox_Tapped(object? sender, TappedEventArgs e)
    {
        var item = (e.Source as Avalonia.Visual)?.FindAncestorOfType<ListBoxItem>(true);

        if (item?.DataContext is ProductoCatalogo producto && DataContext is VentasViewModel vm)
            _ = AgregarResultadoAsync(vm, producto);
    }


    /// <summary>Búsqueda nueva: nada elegido hasta que se use ↑↓.</summary>
    private void CajaRapida_ResultadosCambiaron()
    {
        _resultadoElegidoConFlechas = false;

        if (this.FindControl<ListBox>("ResultadosCajaRapidaListBox") is { } lista)
            lista.SelectedIndex = -1;
    }


    /// <summary>Se mostró la tarjeta del cliente (F9 o el chip): el cursor va a su búsqueda.</summary>
    private void EnfocarClienteCajaRapida()
    {
        Dispatcher.UIThread.Post(() =>
        {
            var caja = this.FindControl<TextBox>("BuscadorClienteTextBox");
            caja?.Focus();
            caja?.SelectAll();
        }, DispatcherPriority.Background);
    }


    /// <summary>Al entrar o salir de la Caja rápida, el foco va al buscador.</summary>
    private void CajaRapida_CambioModo()
    {
        if (DataContext is VentasViewModel { ModoCajaRapida: true } vm)
            vm.TextoBusqueda = string.Empty;

        EnfocarBuscadorProductos();
    }


}
