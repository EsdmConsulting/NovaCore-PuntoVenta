using System;
using System.Threading.Tasks;

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

using Avalonia.Threading;

using NovaCoreESDM.Models.Session;

using NovaCoreESDM.ViewModels.Cancelaciones;
using NovaCoreESDM.ViewModels.CobroTickets;
using NovaCoreESDM.ViewModels.Surtido;
using NovaCoreESDM.ViewModels.Transferencias;
using NovaCoreESDM.ViewModels.Abonos;
using NovaCoreESDM.ViewModels.Saldos;
using NovaCoreESDM.ViewModels.Documentos;
using NovaCoreESDM.ViewModels.Retiros;
using NovaCoreESDM.ViewModels.Configuracion;
using NovaCoreESDM.ViewModels.Cortes;
using NovaCoreESDM.ViewModels.Credito;
using NovaCoreESDM.ViewModels.Devoluciones;
using NovaCoreESDM.ViewModels.Inicio;
using NovaCoreESDM.ViewModels.Reimpresion;
using NovaCoreESDM.ViewModels.Ventas;

namespace NovaCoreESDM.ViewModels;

public partial class MainViewModel : ViewModelBase, IDisposable
{
    // =========================================================
    // MÓDULOS
    // =========================================================

    public InicioViewModel InicioModulo { get; }

    public VentasViewModel VentasModulo { get; }

    public PagoCreditoViewModel PagoCreditoModulo { get; }

    public CortesViewModel CortesModulo { get; }

    public PruebaCorteViewModel PruebaCorteModulo { get; }

    public CancelacionesViewModel CancelacionesModulo { get; }

    public DevolucionesViewModel DevolucionesModulo { get; }

    /// <summary>Tickets que las cajas que solo venden enviaron a esta caja.</summary>
    public CobroTicketsViewModel CobroTicketsModulo { get; }

    public ChecadorAndenViewModel ChecadorAndenModulo { get; } = new();

    public TransferenciasViewModel TransferenciasModulo { get; } = new();

    public AbonoCreditoViewModel AbonoCreditoModulo { get; } = new();

    public SaldosViewModel SaldosModulo { get; } = new();

    public DocumentosCobroViewModel DocumentosCobroModulo { get; } = new();

    public RetiroEfectivoViewModel RetiroEfectivoModulo { get; } = new();

    public ReimpresionViewModel ReimpresionModulo { get; }

    public ConfiguracionViewModel ConfiguracionModulo { get; }


    // =========================================================
    // AUTORIZACIÓN DE ADMINISTRADOR
    // =========================================================
    //
    // La asigna MainWindow (abre la ventana de usuario/contraseña).
    //
    //   parámetros: título y descripción de la ventana
    //   resultado : nombre del administrador, o null si canceló
    // =========================================================

    public Func<string, string, Task<string?>>?
        SolicitarAutorizacionAdministradorAsync { get; set; }


    // =========================================================
    // VISTA ACTUAL
    // =========================================================

    private ViewModelBase _vistaActual;


    public ViewModelBase VistaActual
    {
        get =>
            _vistaActual;

        private set
        {
            if (
                SetProperty(
                    ref _vistaActual,
                    value
                )
            )
            {
                OnPropertyChanged(
                    nameof(EsInicio)
                );

                OnPropertyChanged(
                    nameof(EsNuevaVenta)
                );

                OnPropertyChanged(
                    nameof(EsCajaRapida)
                );

                OnPropertyChanged(
                    nameof(EsPagoCredito)
                );

                OnPropertyChanged(
                    nameof(EsCortes)
                );

                OnPropertyChanged(
                    nameof(EsPruebaCorte)
                );

                OnPropertyChanged(
                    nameof(EsCancelaciones)
                );

                OnPropertyChanged(
                    nameof(EsDevoluciones)
                );

                OnPropertyChanged(
                    nameof(EsCobroTickets)
                );

                OnPropertyChanged(
                    nameof(EsChecadorAnden)
                );

                OnPropertyChanged(
                    nameof(EsTransferencias)
                );

                OnPropertyChanged(
                    nameof(EsAbonoCredito)
                );

                OnPropertyChanged(
                    nameof(EsSaldos)
                );

                OnPropertyChanged(
                    nameof(EsDocumentosCobro)
                );

                OnPropertyChanged(
                    nameof(EsRetiroEfectivo)
                );

                OnPropertyChanged(
                    nameof(EsReimpresion)
                );

                OnPropertyChanged(
                    nameof(EsConfiguracion)
                );
            }
        }
    }


    // =========================================================
    // INFORMACIÓN GENERAL
    // =========================================================

    [ObservableProperty]
    private string _nombreUsuario =
        "Administrador";


    [ObservableProperty]
    private string _nombreSucursal =
        "Sucursal principal";


    [ObservableProperty]
    private string _tituloPagina =
        "Inicio";


    [ObservableProperty]
    private string _subtituloPagina =
        "Resumen general del punto de venta";


    [ObservableProperty]
    private string _fechaActual =
        DateTime.Now.ToString(
            "dddd, dd 'de' MMMM 'de' yyyy"
        );


    // =========================================================
    // TARJETA DE USUARIO (MENÚ LATERAL)
    // =========================================================

    public string UsuarioActual =>
        string.IsNullOrWhiteSpace(PosSession.NombreUsuario)
            ? "Usuario"
            : PosSession.NombreUsuario;


    public string InicialesUsuario
    {
        get
        {
            var partes =
                UsuarioActual.Split(
                    ' ',
                    StringSplitOptions.RemoveEmptyEntries);

            return partes.Length >= 2
                ? $"{char.ToUpper(partes[0][0])}{char.ToUpper(partes[1][0])}"
                : char.ToUpper(partes[0][0]).ToString();
        }
    }


    public string DetalleUsuario
    {
        get
        {
            var caja =
                string.IsNullOrWhiteSpace(PosSession.NombreCaja)
                    ? PosSession.CodigoCaja
                    : PosSession.NombreCaja;

            var estadoTurno =
                PosSession.TieneTurnoActivo
                    ? "Turno abierto"
                    : "Sin turno";

            return string.IsNullOrWhiteSpace(caja)
                ? estadoTurno
                : $"{caja} · {estadoTurno}";
        }
    }


    public bool TurnoAbierto =>
        PosSession.TieneTurnoActivo;


    // "Bodega: BODEGA 14" (vacío si no se conoce).
    public string BodegaActual =>
        string.IsNullOrWhiteSpace(PosSession.NombreBodegas)
            ? string.Empty
            : $"Bodega: {PosSession.NombreBodegas}";


    public bool TieneBodega =>
        !string.IsNullOrWhiteSpace(PosSession.NombreBodegas);


    public string CajaActual =>
        string.IsNullOrWhiteSpace(PosSession.NombreCaja)
            ? string.IsNullOrWhiteSpace(PosSession.CodigoCaja)
                ? "Sin caja"
                : PosSession.CodigoCaja
            : PosSession.NombreCaja;


    // =========================================================
    // RELOJ DEL ENCABEZADO
    // =========================================================

    [ObservableProperty]
    private string _horaActual =
        DateTime.Now.ToString("HH:mm");


    private readonly DispatcherTimer _reloj;


    // =========================================================
    // ESTADOS DEL MENÚ
    // =========================================================

    public bool EsInicio =>
        VistaActual is InicioViewModel;


    public bool EsNuevaVenta =>
        VistaActual is VentasViewModel &&
        !VentasModulo.ModoCajaRapida;


    /// <summary>Caja rápida: la misma venta con la pantalla rápida.</summary>
    public bool EsCajaRapida =>
        VistaActual is VentasViewModel &&
        VentasModulo.ModoCajaRapida;


    /// <summary>Solo las cajas activadas en Configuración ven «Caja rápida».</summary>
    public bool CajaRapidaHabilitada =>
        NovaCoreESDM.Services.Configuration.CajaRapidaConfigurationService.Habilitada;


    public bool EsPagoCredito =>
        VistaActual is PagoCreditoViewModel;


    public bool EsCortes =>
        VistaActual is CortesViewModel;


    public bool EsPruebaCorte =>
        VistaActual is PruebaCorteViewModel;


    public bool EsCancelaciones =>
        VistaActual is CancelacionesViewModel;


    public bool EsDevoluciones =>
        VistaActual is DevolucionesViewModel;


    public bool EsCobroTickets =>
        VistaActual is CobroTicketsViewModel;


    public bool EsChecadorAnden =>
        VistaActual is ChecadorAndenViewModel;


    public bool EsTransferencias =>
        VistaActual is TransferenciasViewModel;


    public bool EsAbonoCredito =>
        VistaActual is AbonoCreditoViewModel;


    public bool EsSaldos =>
        VistaActual is SaldosViewModel;

    public bool EsDocumentosCobro =>
        VistaActual is DocumentosCobroViewModel;


    public bool EsRetiroEfectivo =>
        VistaActual is RetiroEfectivoViewModel;


    /// <summary>La gaveta pasó el tope de efectivo de la caja (solo aviso).</summary>
    public bool HayAlertaEfectivo => NovaCoreESDM.Services.Retiros.AlertaEfectivo.Activa;

    public string TextoAlertaEfectivo => NovaCoreESDM.Services.Retiros.AlertaEfectivo.Texto;

    public string DetalleAlertaEfectivo => NovaCoreESDM.Services.Retiros.AlertaEfectivo.Detalle;

    public string TextoEstadoTurno => TurnoAbierto ? "Turno abierto" : "Sin turno";


    /// <summary>«Cobro de tickets» solo en cajas que cobran (no en las que solo venden).</summary>
    public bool EsCajaQueCobra =>
        !PosSession.CajaSoloVende;


    public bool EsReimpresion =>
        VistaActual is ReimpresionViewModel;


    public bool EsConfiguracion =>
        VistaActual is ConfiguracionViewModel;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public MainViewModel()
    {
        _alCambiarAlertaEfectivo = () =>
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                OnPropertyChanged(nameof(HayAlertaEfectivo));
                OnPropertyChanged(nameof(TextoAlertaEfectivo));
                OnPropertyChanged(nameof(DetalleAlertaEfectivo));
            });
        NovaCoreESDM.Services.Retiros.AlertaEfectivo.Cambio += _alCambiarAlertaEfectivo;
        NovaCoreESDM.Services.Retiros.AlertaEfectivo.Iniciar();

        // Caja que cobra: imprime sola los pases que le envían con F6.
        NovaCoreESDM.Services.CobroTickets.ImpresionAutomaticaCaja.Iniciar();

        // Se entró bien a la caja: la versión actual arrancó sin problema y
        // ya se pueden borrar los respaldos .anterior de la actualización.
        NovaCoreESDM.Services.Actualizacion.ActualizacionService.ConfirmarArranque("inicio de sesión");

        // Abono a crédito ↔ Abono a monedero: cada cliente va en la pantalla
        // que le toca según tenga o no crédito activo; se pasa con el cliente abierto.
        AbonoCreditoModulo.IrAMonedero = async (idCliente, nombre) =>
        {
            await NavegarAsync("Saldos");
            if (VistaActual == SaldosModulo)
                await SaldosModulo.AbrirClientePorIdAsync(idCliente, nombre);
        };
        SaldosModulo.IrACredito = async (idCliente, nombre) =>
        {
            await NavegarAsync("AbonoCredito");
            if (VistaActual == AbonoCreditoModulo)
                await AbonoCreditoModulo.AbrirClientePorIdAsync(idCliente, nombre);
        };

        RetiroEfectivoModulo.VolverAVender = () =>
        {
            NovaCoreESDM.Services.Retiros.AlertaEfectivo.RevisarAhora();
            NavegarCommand.Execute(VentasModulo.ModoCajaRapida ? "CajaRapida" : "NuevaVenta");
        };

        InicioModulo =
            new InicioViewModel();


        VentasModulo =
            new VentasViewModel();


        PagoCreditoModulo =
            new PagoCreditoViewModel();


        CortesModulo =
            new CortesViewModel();


        PruebaCorteModulo =
            new PruebaCorteViewModel();


        CancelacionesModulo =
            new CancelacionesViewModel();


        DevolucionesModulo =
            new DevolucionesViewModel();


        CobroTicketsModulo =
            new CobroTicketsViewModel
            {
                Ventas = VentasModulo
            };


        // Abrir un ticket enviado: queda como la venta actual y se va a Nueva venta.
        CobroTicketsModulo.AbrirTicket =
            async (idVenta, codigoPase) =>
            {
                var ok = await VentasModulo.TomarTicketEnviadoAsync(idVenta, codigoPase);

                if (!ok)
                    return (false, VentasModulo.MensajeError);

                NavegarCommand.Execute("NuevaVenta");

                return (true, null);
            };


        _alCambiarCajaRapida = () =>
            Dispatcher.UIThread.Post(() =>
            {
                OnPropertyChanged(nameof(CajaRapidaHabilitada));

                // Se desactivó estando en la Caja rápida: vuelve a la venta normal.
                if (!CajaRapidaHabilitada && VentasModulo.ModoCajaRapida)
                {
                    VentasModulo.ModoCajaRapida = false;
                    OnPropertyChanged(nameof(EsNuevaVenta));
                    OnPropertyChanged(nameof(EsCajaRapida));
                }
            });

        NovaCoreESDM.Services.Configuration.CajaRapidaConfigurationService.Cambio += _alCambiarCajaRapida;


        _alCambiarModoCaja = () =>
            Dispatcher.UIThread.Post(() => OnPropertyChanged(nameof(EsCajaQueCobra)));

        PosSession.CambioModoCaja += _alCambiarModoCaja;


        ReimpresionModulo =
            new ReimpresionViewModel();


        ConfiguracionModulo =
            new ConfiguracionViewModel();


        // Salir de Reimpresión = volver a Inicio (cierra el acceso admin)
        ReimpresionModulo.Salir =
            () => NavegarCommand.Execute(
                "Inicio"
            );


        // Configuración usa la misma ventana de administrador
        ConfiguracionModulo.SolicitarAutorizacionAdministradorAsync =
            (titulo, descripcion) =>
                SolicitarAutorizacionAdministradorAsync is null
                    ? Task.FromResult<string?>(null)
                    : SolicitarAutorizacionAdministradorAsync(
                        titulo,
                        descripcion);


        // =====================================================
        // NAVEGACIÓN DESDE INICIO
        // =====================================================

        InicioModulo.IrANuevaVenta =
            () => NavegarCommand.Execute(
                "NuevaVenta"
            );


        InicioModulo.IrACortes =
            () => NavegarCommand.Execute(
                "Cortes"
            );


        // =====================================================
        // VISTA INICIAL
        // =====================================================

        _vistaActual =
            InicioModulo;


        // =====================================================
        // RELOJ
        // =====================================================

        _reloj =
            new DispatcherTimer
            {
                Interval = TimeSpan.FromSeconds(15)
            };

        _reloj.Tick +=
            (_, _) =>
            {
                HoraActual =
                    DateTime.Now.ToString("HH:mm");

                FechaActual =
                    DateTime.Now.ToString(
                        "dddd, dd 'de' MMMM 'de' yyyy");
            };

        _reloj.Start();
    }


    // =========================================================
    // LIBERAR (cada inicio de sesión / cambio de caja crea uno nuevo)
    // =========================================================
    //
    // Los eventos estáticos y el reloj mantenían vivo al MainViewModel
    // anterior (y a sus módulos), que seguía reaccionando en segundo plano.
    // La ventana principal llama a Dispose al cerrarse.
    // =========================================================

    private Action? _alCambiarAlertaEfectivo;
    private Action? _alCambiarCajaRapida;
    private Action? _alCambiarModoCaja;
    private bool _liberado;

    public void Dispose()
    {
        if (_liberado)
            return;

        _liberado = true;

        _reloj.Stop();

        if (_alCambiarAlertaEfectivo is not null)
            NovaCoreESDM.Services.Retiros.AlertaEfectivo.Cambio -= _alCambiarAlertaEfectivo;

        if (_alCambiarCajaRapida is not null)
            NovaCoreESDM.Services.Configuration.CajaRapidaConfigurationService.Cambio -= _alCambiarCajaRapida;

        if (_alCambiarModoCaja is not null)
            PosSession.CambioModoCaja -= _alCambiarModoCaja;

        RetiroEfectivoModulo.VolverAVender = null;

        VentasModulo.Liberar();

        foreach (var modulo in new object?[]
                 {
                     InicioModulo, VentasModulo, PagoCreditoModulo, CortesModulo,
                     PruebaCorteModulo, CancelacionesModulo, DevolucionesModulo,
                     CobroTicketsModulo, ReimpresionModulo, ConfiguracionModulo,
                     RetiroEfectivoModulo, ChecadorAndenModulo, TransferenciasModulo,
                     AbonoCreditoModulo, SaldosModulo
                 })
        {
            try
            {
                (modulo as IDisposable)?.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se pudo liberar el módulo {modulo?.GetType().Name}: {ex.Message}");
            }
        }

    }


    // =========================================================
    // NAVEGACIÓN
    // =========================================================

    [RelayCommand]
    private async Task NavegarAsync(
        string? seccion)
    {
        NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar($"ir a {seccion}");

        if (
            string.IsNullOrWhiteSpace(
                seccion
            )
        )
        {
            return;
        }


        // =====================================================
        // CERRAR AUTORIZACIÓN DE CANCELACIONES AL SALIR
        // =====================================================
        //
        // Si actualmente estamos en el módulo de cancelaciones
        // y el usuario navega hacia cualquier otro módulo,
        // cerramos únicamente la autorización administrativa
        // temporal de cancelaciones.
        //
        // La sesión principal del usuario/cajero permanece activa.
        // =====================================================

        if (
            VistaActual is CancelacionesViewModel &&
            seccion != "Cancelaciones"
        )
        {
            await CancelacionesModulo
                .CerrarAutorizacionAsync();
        }


        // =====================================================
        // CERRAR AUTORIZACIÓN DE REIMPRESIÓN AL SALIR
        // =====================================================

        if (
            VistaActual is ReimpresionViewModel &&
            seccion != "Reimpresion"
        )
        {
            await ReimpresionModulo
                .CerrarAutorizacionAsync();
        }


        switch (seccion)
        {
            // =================================================
            // INICIO
            // =================================================

            case "Inicio":

                VistaActual =
                    InicioModulo;

                TituloPagina =
                    "Inicio";

                SubtituloPagina =
                    "Resumen general del punto de venta";

                break;


            // =================================================
            // NUEVA VENTA
            // =================================================

            case "CajaRapida" when CajaRapidaHabilitada:

                VentasModulo.ModoCajaRapida =
                    true;

                VistaActual =
                    VentasModulo;

                TituloPagina =
                    "Caja rápida";

                SubtituloPagina =
                    "Escanea, elige precio y cantidad, y cobra con Enter";

                break;


            case "NuevaVenta":
            case "CajaRapida":

                VentasModulo.ModoCajaRapida =
                    false;

                VistaActual =
                    VentasModulo;

                TituloPagina =
                    "Nueva venta";

                SubtituloPagina =
                    "Selecciona o escanea productos para comenzar";

                break;


            // =================================================
            // PAGAR CRÉDITO
            // =================================================

            case "PagoCredito":

                VistaActual =
                    PagoCreditoModulo;

                TituloPagina =
                    "Pagar crédito";

                SubtituloPagina =
                    "Consulta documentos pendientes y registra abonos";

                break;


            // =================================================
            // CORTES
            // =================================================

            case "Cortes":

                VistaActual =
                    CortesModulo;

                TituloPagina =
                    "Cortes y reportes";

                SubtituloPagina =
                    "Consulta aperturas, cierres y resultados de caja";

                break;


            // =================================================
            // PRUEBA DE CORTE (SIMULACIÓN)
            // =================================================

            case "PruebaCorte":

                VistaActual =
                    PruebaCorteModulo;

                TituloPagina =
                    "Prueba de corte";

                SubtituloPagina =
                    "Simula cortes de caja en cualquier periodo sin afectar la caja";

                break;


            // =================================================
            // CANCELACIONES
            // =================================================

            case "Cancelaciones":

                VistaActual =
                    CancelacionesModulo;

                TituloPagina =
                    "Cancelar ventas";

                SubtituloPagina =
                    "Consulta y cancela ventas finalizadas con autorización administrativa";

                break;


            // =================================================
            // DEVOLUCIONES (CHG-0006)
            // =================================================

            case "CobroTickets":

                VistaActual =
                    CobroTicketsModulo;

                TituloPagina =
                    "Cobro de tickets";

                SubtituloPagina =
                    "Tickets que otras cajas de la sucursal enviaron a esta caja para cobrar";

                await CobroTicketsModulo.IniciarAsync();

                break;


            case "AbonoCredito":

                VistaActual =
                    AbonoCreditoModulo;

                TituloPagina =
                    "Abono a crédito";

                SubtituloPagina =
                    "Clientes CON crédito activo: abonos a su cuenta y su comprobante (F7)";

                await AbonoCreditoModulo.IniciarAsync();

                break;


            case "Saldos":

                VistaActual =
                    SaldosModulo;

                TituloPagina =
                    "Abono a monedero";

                SubtituloPagina =
                    "Clientes SIN crédito: depositan dinero y lo usan después en sus compras con la forma de pago «Saldo» (Ctrl+F7)";

                await SaldosModulo.IniciarAsync();

                break;


            case "DocumentosCobro":

                VistaActual =
                    DocumentosCobroModulo;

                TituloPagina =
                    "Cotizaciones / Remisiones";

                SubtituloPagina =
                    "Cobra en caja las cotizaciones y remisiones marcadas «Se paga en caja»: entra al turno y al corte con su folio";

                await DocumentosCobroModulo.IniciarAsync();

                break;


            case "RetiroEfectivo":

                VistaActual =
                    RetiroEfectivoModulo;

                TituloPagina =
                    "Retiro de efectivo";

                SubtituloPagina =
                    "Retiro parcial autorizado por supervisor; la venta en curso no se pierde (F4)";

                await RetiroEfectivoModulo.IniciarAsync();

                break;


            case "Transferencias":

                VistaActual =
                    TransferenciasModulo;

                TituloPagina =
                    "Transferencias entre bodegas";

                SubtituloPagina =
                    "Enviar, recibir y cerrar el día de traspasos de mercancía (F3)";

                await TransferenciasModulo.IniciarAsync();

                break;


            case "ChecadorAnden":

                VistaActual =
                    ChecadorAndenModulo;

                TituloPagina =
                    "Checador de andén";

                SubtituloPagina =
                    "Escanea la orden de surtido para entregar el pedido; bloquea copias y entregas dobles";

                await ChecadorAndenModulo.IniciarAsync();

                break;


            case "Devoluciones":

                VistaActual =
                    DevolucionesModulo;

                TituloPagina =
                    "Devoluciones";

                SubtituloPagina =
                    "Devuelve productos de ventas pagadas en efectivo con autorización administrativa";

                break;


            // =================================================
            // REIMPRESIÓN DE TICKETS (requiere administrador)
            // =================================================

            case "Reimpresion":

                // Ya estamos dentro: no volver a pedir contraseña.
                if (VistaActual is ReimpresionViewModel)
                {
                    break;
                }


                var administrador =
                    SolicitarAutorizacionAdministradorAsync is null
                        ? null
                        : await SolicitarAutorizacionAdministradorAsync(
                            "Autorizar reimpresión de tickets",
                            "Selecciona un administrador e ingresa su contraseña para reimprimir tickets."
                        );


                // Canceló o no pasó la validación: nos quedamos donde estábamos.
                if (string.IsNullOrWhiteSpace(administrador))
                {
                    return;
                }


                VistaActual =
                    ReimpresionModulo;

                TituloPagina =
                    "Reimpresión de tickets";

                SubtituloPagina =
                    "Reimprime tickets de ventas finalizadas con autorización administrativa";

                await ReimpresionModulo
                    .IniciarAsync(administrador);

                break;


            // =================================================
            // CONFIGURACIÓN
            // =================================================

            case "Configuracion":

                ConfiguracionModulo.Cargar();

                VistaActual =
                    ConfiguracionModulo;

                TituloPagina =
                    "Configuración";

                SubtituloPagina =
                    "Impresora, formato de ticket y ajustes de este equipo";

                break;
        }


        // Nueva venta ↔ Caja rápida es la misma vista: se avisa al menú.
        OnPropertyChanged(nameof(EsNuevaVenta));
        OnPropertyChanged(nameof(EsCajaRapida));
    }
}