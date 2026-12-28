using System;
using System.Threading.Tasks;

using Avalonia;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Cajas;
using NovaCoreESDM.Services.Cancelaciones;
using NovaCoreESDM.Views.Caja;
using NovaCoreESDM.ViewModels;
using NovaCoreESDM.Views.Sesion;

namespace NovaCoreESDM.Views;

public partial class MainWindow
    : Window
{
    // ============================================================
    // ESTADO
    // ============================================================

    private bool
        _cerrandoSesion;

    private bool
        _sidebarColapsado;


    // ============================================================
    // CONSTRUCTOR
    // ============================================================

    public MainWindow()
    {
        InitializeComponent();

        // La versión de pruebas lo dice en el título (no confundirla con producción).
        Title += NovaCoreESDM.Services.Api.AmbienteServidor.SufijoTitulo +
                 " · " + NovaCoreESDM.Services.Api.VersionApp.Texto;

        // ========================================================
        // ESTADO INICIAL
        // ========================================================

        _sidebarColapsado =
            false;

        ActualizarSidebar();


        // ========================================================
        // VENTANA DE AUTORIZACIÓN DE ADMINISTRADOR
        // ========================================================
        //
        // El DataContext (MainViewModel) se asigna después de crear
        // la ventana, por eso se escucha el evento.
        // ========================================================

        DataContextChanged +=
            (_, _) =>
            {
                if (DataContext is MainViewModel viewModel)
                {
                    viewModel.SolicitarAutorizacionAdministradorAsync =
                        MostrarAutorizacionAdministradorAsync;
                }
            };


        // Cada inicio de sesión / cambio de caja crea una ventana y un
        // MainViewModel nuevos: al cerrar se liberan eventos y reloj.
        Closed +=
            (_, _) =>
            {
                if (DataContext is MainViewModel viewModel)
                {
                    viewModel.SolicitarAutorizacionAdministradorAsync = null;
                    viewModel.Dispose();
                }
            };
    }


    // ============================================================
    // COLAPSAR / EXPANDIR MENÚ
    // ============================================================

    private void ToggleSidebar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _sidebarColapsado =
            !_sidebarColapsado;

        ActualizarSidebar();
    }


    // ============================================================
    // NUEVA VENTA
    // ============================================================
    //
    // El Command sigue haciendo la navegación.
    //
    // Este evento solamente colapsa el sidebar para darle
    // más espacio al área de productos.
    // ============================================================

    private void NuevaVenta_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (_sidebarColapsado)
        {
            return;
        }


        _sidebarColapsado =
            true;

        ActualizarSidebar();
    }


    // ============================================================
    // ACTUALIZAR SIDEBAR
    // ============================================================

    private void ActualizarSidebar()
    {
        // El ancho, los textos visibles y el giro de la flecha
        // dependen de la clase "colapsado" (ver estilos en
        // MainWindow.axaml).

        Sidebar.Classes.Set(
            "colapsado",
            _sidebarColapsado);
    }

    // ============================================================
    // CAMBIAR CAJA
    // ============================================================

    private bool _cambiandoCaja;

    private async void CambiarCaja_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (_cambiandoCaja)
            return;

        _cambiandoCaja = true;

        try
        {
            var configuracionService =
                new TerminalConfigurationService();

            var configuracion =
                await configuracionService.ObtenerConfiguracionAsync();

            if (configuracion is null)
            {
                Console.WriteLine(
                    "No existe configuración de caja para cambiar.");
                return;
            }

            // ========================================================
            // 1. SOLICITAR AUTORIZACIÓN ADMINISTRATIVA
            // ========================================================
            // Reutilizamos el mismo listado y endpoint de autorización
            // que utiliza el módulo de cancelación de ventas.
            var ventanaAutorizacion =
                new CambiarCajaAutorizacionWindow();

            var autorizado = await ventanaAutorizacion
                .ShowDialog<bool>(this);

            if (!autorizado)
                return;

            var cancelacionesService =
                new CancelacionesService();

            try
            {
                // ====================================================
                // 2. LIBERAR LA CAJA ACTUAL EN EL SERVIDOR
                // ====================================================
                var cajasService = new CajasService();
                var resultado = await cajasService.LiberarCajaAsync(
                    configuracion.IdCaja);

                if (!resultado.Exito)
                {
                    Console.WriteLine(resultado.Mensaje);
                    await MostrarAvisoAsync(resultado.Mensaje);
                    return;
                }

                // Eliminar el JSON únicamente después de que el servidor
                // confirme la liberación de la caja.
                configuracionService.EliminarConfiguracion();

                // Limpiar el contexto operativo en memoria, pero conservar
                // al usuario autenticado para que no tenga que iniciar sesión
                // otra vez al seleccionar la nueva caja.
                PosSession.LimpiarContextoCaja();
            }
            finally
            {
                // La autorización de cancelaciones es temporal. La cerramos
                // después de comprobar las credenciales y ejecutar el cambio.
                await cancelacionesService.CerrarAutorizacionAsync();
            }

            var selector = new SeleccionarCajaWindow();

            // Evita que cerrar MainWindow termine la aplicación.
            if (Application.Current?.ApplicationLifetime
                is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = selector;
            }

            selector.Show();
            Close();
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"ERROR AL CAMBIAR CAJA: {ex}");

            try
            {
                await MostrarAvisoAsync(
                    "Ocurrió un error al cambiar la caja. " +
                    "Consulta la terminal para ver los detalles.\n\n" +
                    ex.Message);
            }
            catch (Exception dialogEx)
            {
                Console.WriteLine(
                    $"ERROR MOSTRANDO AVISO DE CAMBIO DE CAJA: {dialogEx}");
            }
        }
        finally
        {
            _cambiandoCaja = false;
        }
    }

    // ============================================================
    // AUTORIZACIÓN DE ADMINISTRADOR (reimpresión, configuración)
    // ============================================================

    private async Task<string?> MostrarAutorizacionAdministradorAsync(
        string titulo,
        string descripcion)
    {
        var ventana =
            new AutorizacionAdministradorWindow(
                titulo,
                descripcion);

        return await ventana
            .ShowDialog<string?>(this);
    }


    private async Task MostrarAvisoAsync(string mensaje)
    {
        var dialogo = new Window
        {
            Title = "Cambiar caja",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            CanResize = false,
            Content = new StackPanel
            {
                Margin = new Thickness(24),
                Spacing = 18,
                Children =
                {
                    new TextBlock
                    {
                        Text = mensaje,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    },
                    new Button
                    {
                        Content = "Aceptar",
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        MinWidth = 100
                    }
                }
            }
        };

        if (dialogo.Content is StackPanel panel && panel.Children[1] is Button boton)
            boton.Click += (_, _) => dialogo.Close();

        await dialogo.ShowDialog(this);
    }


    // ============================================================
    // BOTÓN CERRAR SESIÓN
    // ============================================================

    private async void CerrarSesion_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (_cerrandoSesion)
        {
            return;
        }


        // ========================================================
        // MOSTRAR VENTANA SEGÚN EL ESTADO DEL TURNO
        // ========================================================

        var ventana =
            new CerrarSesionWindow(
                PosSession.TieneTurnoActivo,
                PosSession.IdTurno,
                PosSession.NombreCaja);


        var resultado =
            await ventana
                .ShowDialog<CerrarSesionWindow.ResultadoCerrarSesion>(
                    this);


        // ========================================================
        // VOLVER
        // ========================================================

        if (resultado ==
            CerrarSesionWindow.ResultadoCerrarSesion.Cancelar)
        {
            return;
        }


        // ========================================================
        // IR A REALIZAR CORTE
        // ========================================================

        if (resultado ==
            CerrarSesionWindow.ResultadoCerrarSesion.IrACorte)
        {
            IrACortes();

            return;
        }


        // ========================================================
        // CERRAR SESIÓN
        // ========================================================

        if (resultado ==
            CerrarSesionWindow.ResultadoCerrarSesion.CerrarSesion)
        {
            await CerrarSesionAsync();
        }
    }


    // ============================================================
    // NAVEGAR A CORTES
    // ============================================================

    private void IrACortes()
    {
        if (DataContext is not MainViewModel viewModel)
        {
            return;
        }


        if (!viewModel.NavegarCommand
                .CanExecute(
                    "Cortes"))
        {
            return;
        }


        viewModel.NavegarCommand
            .Execute(
                "Cortes");
    }


    // ============================================================
    // CERRAR SESIÓN
    // ============================================================

    private async Task CerrarSesionAsync()
    {
        if (_cerrandoSesion)
        {
            return;
        }


        try
        {
            _cerrandoSesion =
                true;


            /**
             * MUY IMPORTANTE:
             *
             * Cerrar sesión NO significa cerrar turno.
             *
             * Si existe un turno ABIERTO:
             *
             * - NO llamamos cerrar.php
             * - NO modificamos PostgreSQL
             * - NO borramos IdTurnoActivo del archivo local
             * - NO eliminamos la configuración de caja
             *
             * Únicamente desaparece el usuario actual de memoria.
             */


            // ====================================================
            // 1. LIMPIAR SESIÓN EN MEMORIA
            // ====================================================

            PosSession
                .LimpiarSesion();

            NovaCoreESDM.Services.Offline.SesionLocal
                .OlvidarEnMemoria();


            // ====================================================
            // 2. CREAR LOGIN
            // ====================================================

            var loginWindow =
                new LoginWindow();


            // ====================================================
            // 3. ESTABLECER LOGIN COMO VENTANA PRINCIPAL
            // ====================================================

            if (Application.Current?
                    .ApplicationLifetime
                is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow =
                    loginWindow;
            }


            // ====================================================
            // 4. MOSTRAR LOGIN
            // ====================================================

            loginWindow
                .Show();


            /**
             * Primero mostramos Login y DESPUÉS cerramos
             * MainWindow.
             *
             * De esta forma nunca dejamos la aplicación
             * sin ninguna ventana abierta.
             */


            // ====================================================
            // 5. CERRAR MAINWINDOW
            // ====================================================

            Close();


            await Task.CompletedTask;
        }
        catch (Exception ex)
        {
            _cerrandoSesion =
                false;


            Console.WriteLine(
                "====================================");


            Console.WriteLine(
                "ERROR AL CERRAR SESIÓN:");


            Console.WriteLine(
                ex);


            Console.WriteLine(
                "====================================");
        }
    }



protected override void OnKeyDown(Avalonia.Input.KeyEventArgs e)
{
    if (e.Key == Avalonia.Input.Key.F12)
    {
        e.Handled = true;
        return; 
    }

    // Teclado estilo SAN (Configuración, por equipo): F8 abre la bandeja de
    // cobro y Shift+F10 el menú de caja (F10 sola también, fuera de la venta
    // o en la caja que solo vende; en la venta de la caja que cobra, cobra) con lo que en NovaCore tiene tecla propia
    // (retiro, reimpresión, abono, transferencias…). F3, F4 y F7 no son
    // globales en SAN: en la venta son buscar, precio y pedido.
    if (NovaCoreESDM.Services.Configuration.TecladoConfigurationService.EsSan &&
        e.Key == Avalonia.Input.Key.F10 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.Shift &&
        DataContext is MainViewModel vmMenuSan)
    {
        // Shift+F10: menú de caja (en la venta, F10 sola cobra).
        e.Handled = true;
        _ = AbrirMenuCajaSanAsync(vmMenuSan);
        return;
    }

    if (NovaCoreESDM.Services.Configuration.TecladoConfigurationService.EsSan &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.None &&
        DataContext is MainViewModel vmSan)
    {
        switch (e.Key)
        {
            case Avalonia.Input.Key.F8:
                e.Handled = true;
                if (!NovaCoreESDM.Models.Session.PosSession.CajaSoloVende &&
                    vmSan.NavegarCommand.CanExecute("CobroTickets"))
                    vmSan.NavegarCommand.Execute("CobroTickets");
                return;

            case Avalonia.Input.Key.F10:
                e.Handled = true;
                _ = AbrirMenuCajaSanAsync(vmSan);
                return;

            case Avalonia.Input.Key.F3:
            case Avalonia.Input.Key.F4:
            case Avalonia.Input.Key.F7:
                base.OnKeyDown(e);
                return;
        }
    }

    // F3: transferencias entre bodegas.
    if (e.Key == Avalonia.Input.Key.F3 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.None &&
        DataContext is MainViewModel vmTransferencias &&
        vmTransferencias.NavegarCommand.CanExecute("Transferencias"))
    {
        e.Handled = true;
        vmTransferencias.NavegarCommand.Execute("Transferencias");
        return;
    }

    // F4: retiro parcial de efectivo (modal; la venta en curso no se pierde).
    if (e.Key == Avalonia.Input.Key.F4 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.None)
    {
        e.Handled = true;
        if (DataContext is MainViewModel vmRetiro && vmRetiro.NavegarCommand.CanExecute("RetiroEfectivo"))
            vmRetiro.NavegarCommand.Execute("RetiroEfectivo");
        return;
    }

    // Ctrl+F7: saldos de clientes (depósitos y devoluciones).
    if (e.Key == Avalonia.Input.Key.F7 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.Control)
    {
        e.Handled = true;
        if (DataContext is MainViewModel vmSaldos && vmSaldos.NavegarCommand.CanExecute("Saldos"))
            vmSaldos.NavegarCommand.Execute("Saldos");
        return;
    }

    // F7: abono a crédito (modal, desde cualquier pantalla).
    if (e.Key == Avalonia.Input.Key.F7 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.None)
    {
        e.Handled = true;
        if (DataContext is MainViewModel vmAbono && vmAbono.NavegarCommand.CanExecute("AbonoCredito"))
            vmAbono.NavegarCommand.Execute("AbonoCredito");
        return;
    }

    // F8: reimpresión (pide la autorización de administrador como el menú).
    if (e.Key == Avalonia.Input.Key.F8 &&
        e.KeyModifiers == Avalonia.Input.KeyModifiers.None &&
        DataContext is MainViewModel viewModel &&
        viewModel.NavegarCommand.CanExecute("Reimpresion"))
    {
        e.Handled = true;
        viewModel.NavegarCommand.Execute("Reimpresion");
        return;
    }

    base.OnKeyDown(e);
}






private bool _menuCajaSanAbierto;

private async System.Threading.Tasks.Task AbrirMenuCajaSanAsync(MainViewModel vm)
{
    if (_menuCajaSanAbierto)
        return;

    _menuCajaSanAbierto = true;

    try
    {
        var seccion = await new NovaCoreESDM.Views.Teclado.MenuCajaWindow().ShowDialog<string?>(this);

        if (!string.IsNullOrEmpty(seccion) && vm.NavegarCommand.CanExecute(seccion))
            vm.NavegarCommand.Execute(seccion);
    }
    finally
    {
        _menuCajaSanAbierto = false;
    }
}


// Aviso de tope de efectivo en la barra: abre el retiro.
private void RetiroEfectivo_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
{
    if (DataContext is MainViewModel vm && vm.NavegarCommand.CanExecute("RetiroEfectivo"))
        vm.NavegarCommand.Execute("RetiroEfectivo");
}
}
