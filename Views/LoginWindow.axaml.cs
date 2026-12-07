using System;
using System.Globalization;
using System.Linq;
using Avalonia;

using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Threading;

using NovaCoreESDM.Models.Session;

using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.Services.Turnos;

using NovaCoreESDM.ViewModels;

using NovaCoreESDM.Views.Caja;
using NovaCoreESDM.Views.Turno;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Views;

public partial class LoginWindow : Window
{
    private readonly LoginViewModel
        _viewModel;

    private readonly TerminalConfigurationService
        _terminalConfigurationService;

    private readonly TurnosService
        _turnosService;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public LoginWindow()
    {
        InitializeComponent();

        // La versión de pruebas lo dice en el título (no confundirla con producción).
        Title += NovaCoreESDM.Services.Api.AmbienteServidor.SufijoTitulo +
                 " · " + NovaCoreESDM.Services.Api.VersionApp.Texto;

        // Versión a la vista: así se sabe si se abrió un ejecutable viejo.
        TextoPie.Text += " · " + NovaCoreESDM.Services.Api.VersionApp.Texto;


        _viewModel =
            new LoginViewModel();


        _terminalConfigurationService =
            new TerminalConfigurationService();


        _turnosService =
            new TurnosService();


        DataContext =
            _viewModel;


        _viewModel.InicioSesionExitoso +=
            OnInicioSesionExitoso;


        IniciarReloj();


        // CHG-0003: con la lista de la caja se elige el nombre; sin ella,
        // el usuario se escribe como siempre.
        _viewModel.UsuarioElegido += EnfocarContrasena;
        _viewModel.ListaMostrada += EnfocarBusqueda;

        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(LoginViewModel.ModoManual) && _viewModel.ModoManual)
                Dispatcher.UIThread.Post(() => CampoUsuario.Focus(), DispatcherPriority.Input);
        };

        Opened += async (_, _) =>
        {
            // Versión nueva ya descargada: se instala aquí, con nadie trabajando.
            await NovaCoreESDM.Views.Comun.InstaladorActualizacion.IntentarAsync(this);

            CampoUsuario.Focus();

            try
            {
                await _viewModel.CargarCatalogoAsync();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se cargó la lista de usuarios: {ex.Message}");
            }
        };
    }


    // =========================================================
    // LISTA DE USUARIOS (CHG-0003)
    // =========================================================

    private void EnfocarContrasena() =>
        Dispatcher.UIThread.Post(() => CampoContrasena.Focus(), DispatcherPriority.Input);

    private void EnfocarBusqueda() =>
        Dispatcher.UIThread.Post(() => CampoBusqueda.Focus(), DispatcherPriority.Input);


    private void Busqueda_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        switch (e.Key)
        {
            // Una sola coincidencia: Enter la elige.
            case Avalonia.Input.Key.Enter:
                e.Handled = true;
                _viewModel.ElegirUnicoResultado();
                break;

            // Flecha abajo: pasar a los nombres para moverse con el teclado.
            case Avalonia.Input.Key.Down:
                var primero = ListaUsuarios.ContainerFromIndex(0);
                if (primero is Avalonia.Controls.Presenters.ContentPresenter { Child: Button boton })
                {
                    boton.Focus(Avalonia.Input.NavigationMethod.Directional);
                    e.Handled = true;
                }
                else if (primero is Button directo)
                {
                    directo.Focus(Avalonia.Input.NavigationMethod.Directional);
                    e.Handled = true;
                }
                break;
        }
    }


    private void Contrasena_KeyDown(object? sender, Avalonia.Input.KeyEventArgs e)
    {
        // Esc regresa a la lista para elegir otro nombre.
        if (e.Key == Avalonia.Input.Key.Escape && _viewModel.HayUsuarioSeleccionado)
        {
            e.Handled = true;
            _viewModel.VolverAListaCommand.Execute(null);
        }
    }


    // =========================================================
    // RELOJ DEL PANEL DE MARCA
    // =========================================================

    private void IniciarReloj()
    {
        var cultura =
            new CultureInfo("es-MX");

        void Actualizar()
        {
            var ahora =
                DateTime.Now;

            TextoHora.Text =
                ahora.ToString("HH:mm", cultura);

            var fecha =
                ahora.ToString("dddd, d 'de' MMMM 'de' yyyy", cultura);

            TextoFecha.Text =
                char.ToUpper(fecha[0], cultura) + fecha[1..];
        }

        Actualizar();

        var reloj =
            new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(1)
            };

        reloj.Tick += (_, _) => Actualizar();

        reloj.Start();

        Closed += (_, _) => reloj.Stop();
    }


    // =========================================================
    // INICIO DE SESIÓN CORRECTO
    // =========================================================

    private void AbrirVentanaPrincipal()
    {
        var mainWindow =
            new MainWindow
            {
                DataContext =
                    new MainViewModel()
            };

        if (Application.Current?.ApplicationLifetime
            is IClassicDesktopStyleApplicationLifetime desktopLifetime)
        {
            desktopLifetime.MainWindow = mainWindow;
        }

        mainWindow.Show();
        Close();
    }


    private async void OnInicioSesionExitoso()
    {
        try
        {
            // =================================================
            // 1. OBTENER CONFIGURACIÓN LOCAL DE ESTA TERMINAL
            // =================================================

            var configuracion =
                await _terminalConfigurationService
                    .ObtenerConfiguracionAsync();


            // =================================================
            // 2. ESTA PC TODAVÍA NO TIENE CAJA CONFIGURADA
            // =================================================

            if (configuracion is null)
            {
                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "ESTA TERMINAL NO TIENE CAJA CONFIGURADA.");

                Console.WriteLine(
                    "Se abrirá la selección de caja.");

                Console.WriteLine(
                    "====================================");


                var seleccionarCajaWindow =
                    new SeleccionarCajaWindow();

              if (Application.Current?.ApplicationLifetime
                    is IClassicDesktopStyleApplicationLifetime desktopLifetime)
                {
                    desktopLifetime.MainWindow = seleccionarCajaWindow;
                }

                seleccionarCajaWindow.Show();
                Close();

                return;
            }


            // =================================================
            // 3. GUARDAR CONTEXTO DE LA TERMINAL EN POSSESSION
            // =================================================

            /*
             * La caja pertenece a esta computadora.
             *
             * No importa qué usuario haya iniciado sesión:
             * la terminal conserva su caja configurada.
             */

            PosSession.IdEmpresa =
                configuracion.IdEmpresa;


            PosSession.IdUnidadOperativa =
                configuracion.IdUnidadOperativa;


            PosSession.IdCaja =
                configuracion.IdCaja;


            PosSession.CodigoCaja =
                configuracion.CodigoCaja;


            PosSession.NombreCaja =
                configuracion.NombreCaja;

            PosSession.CajaSoloVende =
                configuracion.SoloVende;

            // Bodega(s) de la caja: si la config guardada no las tiene
            // (caja asignada con una versión anterior) se consultan y guardan.
            await _terminalConfigurationService.ObtenerNombreUnidadAsync();

            PosSession.NombreBodegas =
                (await _terminalConfigurationService.ObtenerConfiguracionAsync())
                    ?.BodegasNombre ?? string.Empty;


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "TERMINAL CONFIGURADA:");

            Console.WriteLine(
                $"IdEmpresa: {PosSession.IdEmpresa}");

            Console.WriteLine(
                $"IdUnidadOperativa: {PosSession.IdUnidadOperativa}");

            Console.WriteLine(
                $"IdCaja: {PosSession.IdCaja}");

            Console.WriteLine(
                $"CodigoCaja: {PosSession.CodigoCaja}");

            Console.WriteLine(
                $"NombreCaja: {PosSession.NombreCaja}");

            Console.WriteLine(
                $"IdTurnoActivo local: {configuracion.IdTurnoActivo}");

            Console.WriteLine(
                "====================================");


            // =================================================
            // 4. CONSULTAR TURNO REAL DE LA CAJA EN SERVIDOR
            // =================================================

            /*
             * IMPORTANTE:
             *
             * IdTurnoActivo del archivo local es únicamente
             * una referencia/cache.
             *
             * La verdad sobre si existe un turno ABIERTO
             * está en PostgreSQL.
             */

            // Corte hecho sin conexión que aún no se cierra en el servidor: con
            // esta sesión nueva se envía ahora (ventas, abonos y luego el corte),
            // para no volver a entrar a un turno que ya se cortó.
            if (ConexionService.EstaEnLinea &&
                CorteDiferidoService.ObtenerPendientes().Any(c => c.IdCaja == configuracion.IdCaja && c.Estado == CorteDiferido.EstadoPendiente))
            {
                _viewModel.MensajeError = "Cerrando el corte que se hizo sin conexión…";

                for (var intento = 0; intento < 20 && CorteDiferidoService.ObtenerPendientes()
                         .Any(c => c.IdCaja == configuracion.IdCaja && c.Estado == CorteDiferido.EstadoPendiente); intento++)
                {
                    await VentasPendientesService.EnviarPendientesAsync();
                    await System.Threading.Tasks.Task.Delay(1000);
                }

                _viewModel.MensajeError = string.Empty;
            }

            var resultadoTurno =
                await _turnosService
                    .ObtenerTurnoActualAsync(
                        configuracion.IdCaja);

            // La plataforma pudo marcar o desmarcar la caja como «solo vende».
            if (resultadoTurno.Res == 1 &&
                resultadoTurno.Data?.CajaSoloVende is { } soloVende)
            {
                PosSession.CajaSoloVende = soloVende;
            }


            // =================================================
            // 5. ERROR CONSULTANDO EL TURNO
            // =================================================

            /*
             * NO debemos interpretar un error del servidor
             * como "no existe turno".
             *
             * Si no pudimos verificar el turno,
             * nos quedamos en Login.
             */

            if (resultadoTurno.Res != 1 &&
                !ConexionService.EstaEnLinea &&
                configuracion.IdTurnoActivo is > 0)
            {
                // Sin internet: se continúa con el último turno abierto
                // de esta caja. Las ventas se enviarán al regresar la conexión.
                PosSession.IdTurno =
                    configuracion.IdTurnoActivo.Value;

                AbrirVentanaPrincipal();
                return;
            }

            if (resultadoTurno.Res != 1)
            {
                PosSession.LimpiarTurno();

                if (!ConexionService.EstaEnLinea)
                {
                    _viewModel.MensajeError =
                        "No hay internet y esta caja no tiene un turno abierto. Para abrir turno se necesita conexión.";
                    return;
                }


                _viewModel.MensajeError =
                    string.IsNullOrWhiteSpace(
                        resultadoTurno.Msg)

                        ? "No fue posible verificar el turno actual de esta caja."

                        : resultadoTurno.Msg;


                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "ERROR CONSULTANDO TURNO:");

                Console.WriteLine(
                    _viewModel.MensajeError);

                Console.WriteLine(
                    "====================================");


                return;
            }


            // =================================================
            // 6. EXISTE UN TURNO ABIERTO
            // =================================================

            if (
                resultadoTurno.Data is not null &&
                resultadoTurno.Data.Id > 0
            )
            {
                var turno =
                    resultadoTurno.Data;


                if (CorteDiferidoService.TieneCortePendiente(turno.Id))
                {
                    var pendiente = CorteDiferidoService.ObtenerPendientes().First(c => c.IdTurno == turno.Id);

                    _viewModel.MensajeError =
                        $"El turno {turno.Id} tiene un corte hecho sin conexión que todavía no se cierra en el servidor" +
                        (string.IsNullOrWhiteSpace(pendiente.UltimoError) ? "." : $" ({pendiente.UltimoError}).") +
                        " Espera un momento e inicia sesión de nuevo.";
                    return;
                }


                // =============================================
                // ESTABLECER TURNO EN LA SESIÓN ACTUAL
                // =============================================

                PosSession.IdTurno =
                    turno.Id;


                // =============================================
                // SINCRONIZAR ARCHIVO LOCAL
                // =============================================

                /*
                 * Si el archivo decía:
                 *
                 * IdTurnoActivo = null
                 *
                 * o incluso tenía otro turno viejo,
                 * lo corregimos con el valor real del servidor.
                 */

                await _terminalConfigurationService
                    .GuardarTurnoActivoAsync(
                        turno.Id);


                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "TURNO ABIERTO RECUPERADO DEL SERVIDOR:");

                Console.WriteLine(
                    $"IdTurno: {turno.Id}");

                Console.WriteLine(
                    $"IdCaja: {turno.IdCaja}");

                Console.WriteLine(
                    $"Caja: {turno.CajaNombre}");

                Console.WriteLine(
                    $"CodigoCaja: {turno.CajaCodigo}");

                Console.WriteLine(
                    $"Estado: {turno.Estado}");

                Console.WriteLine(
                    $"Usuario apertura: {turno.UsuarioAperturaNombre}");

                Console.WriteLine(
                    $"Fondo inicial: {turno.FondoInicial}");

                Console.WriteLine(
                    $"Fecha apertura: {turno.FechaApertura}");

                Console.WriteLine(
                    "====================================");


                // =============================================
                // ENTRAR DIRECTAMENTE AL POS
                // =============================================

                AbrirVentanaPrincipal();

                return;
            }


            // =================================================
            // 7. NO EXISTE TURNO ABIERTO
            // =================================================

            /*
             * Si llegamos aquí:
             *
             * resultadoTurno.Res == 1
             * resultadoTurno.Data == null
             *
             * Es decir:
             *
             * PostgreSQL confirmó correctamente que esta caja
             * NO tiene ningún turno ABIERTO.
             */


            PosSession.LimpiarTurno();


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "NO EXISTE TURNO ABIERTO.");

            Console.WriteLine(
                $"IdCaja: {configuracion.IdCaja}");

            Console.WriteLine(
                $"Caja: {configuracion.NombreCaja}");

            Console.WriteLine(
                $"Turno guardado localmente: {configuracion.IdTurnoActivo}");

            Console.WriteLine(
                "Se solicitará apertura de un nuevo turno.");

            Console.WriteLine(
                "====================================");


            // =================================================
            // 8. ABRIR PANTALLA DE APERTURA
            // =================================================

            var aperturaTurnoWindow =
                new AperturaTurnoWindow();

            if (Application.Current?.ApplicationLifetime
                is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = aperturaTurnoWindow;
            }

            aperturaTurnoWindow.Show();
            Close();
        }
        catch (Exception ex)
        {
            // =================================================
            // ERROR GENERAL
            // =================================================

            PosSession.LimpiarTurno();


            _viewModel.MensajeError =
                $"No fue posible preparar la terminal: {ex.Message}";


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR PREPARANDO TERMINAL:");

            Console.WriteLine(
                ex);

            Console.WriteLine(
                "====================================");
        }
    }


    // =========================================================
    // TEMPORAL: PRUEBA DEL CAJÓN DE EFECTIVO
    // =========================================================

    private async void AbrirCajonPrueba_Click(
        object? sender,
        RoutedEventArgs e)
    {
        try
        {
            var printerService =
                new WindowsRawPrinterService();


            var resultado =
                await printerService
                    .AbrirCajonAsync();


            if (resultado)
            {
                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "COMANDO DE APERTURA ENVIADO AL CAJÓN");

                Console.WriteLine(
                    "====================================");
            }
            else
            {
                Console.WriteLine(
                    "La impresora no confirmó el comando del cajón.");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR AL ABRIR CAJÓN:");

            Console.WriteLine(
                ex.Message);

            Console.WriteLine(
                "====================================");
        }
    }


    // =========================================================
    // LIMPIEZA
    // =========================================================

    protected override void OnClosed(
        EventArgs e)
    {
        _viewModel.InicioSesionExitoso -=
            OnInicioSesionExitoso;

        _viewModel.UsuarioElegido -= EnfocarContrasena;
        _viewModel.ListaMostrada -= EnfocarBusqueda;


        base.OnClosed(e);
    }
}