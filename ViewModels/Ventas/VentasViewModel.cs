using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;
using NovaCoreESDM.Models.Credito;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Productos;
using NovaCoreESDM.Services.Ventas;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Printing;
namespace NovaCoreESDM.ViewModels.Ventas;
using NovaCoreESDM.Services.WhatsApp;
using System.Linq;
using NovaCoreESDM.Models.Tickets;
using System.Collections.Generic;

using NovaCoreESDM.Models.Clientes;
using NovaCoreESDM.Services.Clientes;
using NovaCoreESDM.Services.Credito;
using NovaCoreESDM.Desktop.Services.MercadoPago;


public partial class VentasViewModel : ViewModelBase
{
    // =========================================================
    // SERVICES
    // =========================================================

    private readonly ProductosService _productosService;

    private readonly TerminalConfigurationService
        _terminalConfigurationService;

    private readonly VentasService _ventasService;
    
    private readonly MercadoPagoService _mercadoPagoService;
    
    private readonly TicketVentaService
        _ticketVentaService =
            new();
    
    private readonly WindowsRawPrinterService
        _printerService =
            new();
    
    private readonly WhatsAppService
        _whatsAppService;
    
    private readonly ProductoImagenService
        _productoImagenService;
    
    private readonly List<ProductoCatalogo>
        _productosCatalogoCompleto =
            new();
    
    private readonly ClientesService
        _clientesService;
    
    private readonly CreditoService
        _creditoService;


    // =========================================================
    // COLECCIONES
    // =========================================================

    // Solo se dibujan las tarjetas de una página (y más al bajar con el
    // scroll): crear las 2,000+ tarjetas juntas era lo que hacía lenta la
    // pantalla de Nueva venta. La búsqueda sigue siendo sobre todo el catálogo.
    public const int ProductosPorPagina = 40;

    private ObservableCollection<ProductoCatalogo> _productos = new();

    public ObservableCollection<ProductoCatalogo> Productos
    {
        get => _productos;
        private set
        {
            _productos = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Todos los productos que cumplen la búsqueda actual (o el catálogo completo).</summary>
    private List<ProductoCatalogo> _resultadosCatalogo = new();

    public int TotalResultadosCatalogo => _resultadosCatalogo.Count;

    public bool HayMasProductos => Productos.Count < _resultadosCatalogo.Count;


    /// <summary>Muestra la primera página de resultados (un solo cambio para la pantalla).</summary>
    private void MostrarResultados(List<ProductoCatalogo> resultados)
    {
        var anteriores = Productos;

        _resultadosCatalogo = resultados;
        Productos = new ObservableCollection<ProductoCatalogo>(resultados.Take(ProductosPorPagina));
        OnPropertyChanged(nameof(TotalResultadosCatalogo));
        OnPropertyChanged(nameof(TieneProductosDisponibles));

        // Memoria: solo las tarjetas en pantalla (y el carrito) guardan su foto.
        // Las demás la sueltan; si vuelven a verse, sale de la caché o se descarga.
        SoltarImagenesFueraDePantalla(anteriores);
        _ = CargarImagenesProductosAsync();
    }

    private void SoltarImagenesFueraDePantalla(IEnumerable<ProductoCatalogo> anteriores)
    {
        // El carrito guarda su propia copia de la foto; aquí solo se sueltan
        // las de las tarjetas del catálogo que ya no se ven.
        var visibles = new HashSet<ProductoCatalogo>(Productos);

        foreach (var producto in anteriores)
        {
            if (!visibles.Contains(producto))
                producto.ImagenBitmap = null;
        }
    }


    /// <summary>Agrega la siguiente página (al llegar al final del scroll).</summary>
    public void CargarMasProductos()
    {
        if (!HayMasProductos)
            return;

        foreach (var producto in _resultadosCatalogo.Skip(Productos.Count).Take(ProductosPorPagina).ToList())
            Productos.Add(producto);

        _ = CargarImagenesProductosAsync();
    }

    public ObservableCollection<DetalleVenta> Carrito { get; }
        = new();


    // =========================================================
    // CLIENTE / BÚSQUEDA
    // =========================================================

    [ObservableProperty]
    private string _clienteSeleccionado =
        "Cliente mostrador";
    
    // =========================================================
    // CLIENTES
    // =========================================================

    public ObservableCollection<ClientePos>
        ClientesEncontrados { get; } =
        new();


    [ObservableProperty]
    private string _textoBusquedaCliente =
        string.Empty;


    [ObservableProperty]
    private ClientePos? _clientePosSeleccionado;


    [ObservableProperty]
    private bool _mostrarSugerenciasClientes;


    // Evita volver a buscar cuando nosotros mismos
    // escribimos el nombre del cliente seleccionado.
    private bool
        _ignorandoCambioBusquedaCliente;


    // Sirve para ignorar respuestas viejas si el cajero
    // escribe muy rápido.
    private int
        _versionBusquedaCliente;
    

    [ObservableProperty]
    private string _textoBusqueda =
        string.Empty;


    // =========================================================
    // MENSAJES / CARGA
    // =========================================================

    [ObservableProperty]
    private string _mensajeError =
        string.Empty;

    /// <summary>
    /// Aviso informativo (naranja) que manda el servidor, por ejemplo
    /// «se vendió sin existencia». No se borra cuando la siguiente
    /// operación sale bien: el cajero lo cierra o se va al terminar la venta.
    /// </summary>
    [ObservableProperty]
    private string _mensajeAviso =
        string.Empty;

    [RelayCommand]
    private void CerrarAviso() =>
        MensajeAviso = string.Empty;

    private void MostrarAviso(string? aviso)
    {
        if (!string.IsNullOrWhiteSpace(aviso))
            MensajeAviso = aviso.Trim();
    }

    [ObservableProperty]
    private bool _estaCargandoProductos;

    [ObservableProperty]
    private bool _estaProcesandoVenta;


    // =========================================================
    // VENTA ACTUAL
    // =========================================================

    [ObservableProperty]
    private int _idVentaActual;

    [ObservableProperty]
    private string _folioVentaActual =
        string.Empty;

    [ObservableProperty]
    private string _uuidVentaActual =
        string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaldoPendiente))]
    [NotifyPropertyChangedFor(nameof(TienePagosParciales))]
    private decimal _montoPagadoActual;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SaldoPendiente))]
    [NotifyPropertyChangedFor(nameof(TienePagosParciales))]
    private decimal _saldoActual;
    
    // =========================================================
    // FINALZIAR VENTA ACTUAL
    // ========================================================= 
    
    
    [ObservableProperty]
    private string _ultimoFolioTicket =
        string.Empty;

    [ObservableProperty]
    private bool _ventaFinalizadaCorrectamente;

    // Aviso que debe verse al terminar la venta (no lo borra la limpieza).
    private string? _avisoDespuesDeVenta;
    
    
// =========================================================
// GENERAR TICKETS
// =========================================================

    [ObservableProperty]
    private decimal _ultimoMontoRecibido;

    [ObservableProperty]
    private decimal _ultimoCambio;

    /// <summary>Efectivo recibido y cambio de la venta que se acaba de terminar.</summary>
    public decimal RecibidoVentaFinalizada { get; private set; }
    public decimal CambioVentaFinalizada { get; private set; }

    // Efectivo que entregó el cliente y su cambio en la venta en curso (se
    // suman si pagó en efectivo más de una vez); salen en el ticket.
    private int _idVentaEfectivoTicket;

    // Cuenta(s) a la(s) que transfirió el cliente en esta venta (para el ticket).
    private int _idVentaCuentasTransferencia;
    private readonly List<string> _cuentasTransferenciaTicket = new();
    private readonly List<string> _clientesTransferenciaTicket = new();
    // Parte de las transferencias de esta venta que fue por depósito.
    private decimal _depositoTicket;
    private decimal _efectivoRecibidoTicket;
    private decimal _cambioTicket;


    // =========================================================
    // PROPIEDADES CALCULADAS DEL CARRITO
    // =========================================================

    public bool CarritoVacio =>
        Carrito.Count == 0;

    public bool TieneProductos =>
        Carrito.Count > 0;

    public bool TieneProductosDisponibles =>
        _resultadosCatalogo.Count > 0;

    public decimal CantidadProductos =>
        Carrito.Sum(item => item.Cantidad);

    public decimal Subtotal =>
        Carrito.Sum(item => item.Importe);

    public decimal Total =>
        Subtotal;

    public decimal SaldoPendiente =>
        Math.Max(0m, Total - MontoPagadoActual);

    public bool TienePagosParciales =>
        MontoPagadoActual > 0 && SaldoPendiente > 0;

    public string TextoCantidadProductos =>
        CantidadProductos == 1m
            ? "1 producto"
            : $"{CantidadProductos:0.###} productos";


// =========================================================
// EVENTOS
// =========================================================

/*
 * VentasView escucha este evento para abrir:
 *
 * SeleccionarPresentacionWindow
 */
    public event Action<ProductoCatalogo>?
        SolicitarSeleccionPresentacion;

    public event Action<DetalleVenta>?
        SolicitarEditarCantidad;

    public event Action?
        SolicitarCobro;

    public event Func<
        TicketVenta,
        Task<string?>
    >? SolicitarEntregaTicket;

    public event Func<
        Task<string?>
    >? SolicitarTelefonoWhatsApp;

    /// <summary>Venta con factura: la vista abre la ventana de timbrado (id, folio, total).</summary>
    public event Func<
        int,
        string,
        decimal,
        Task<NovaCoreESDM.Models.Facturacion.ResultadoFactura?>
    >? SolicitarFactura;
    
    public event Func<
        string,
        Task
    >? SolicitarConfirmacionVentaFinalizada;
    
    // =========================================================
    // SOLICITAR CAMBIO DE PRECIO
    // =========================================================

    public event Action<DetalleVenta>?
        SolicitarCambioPrecio;

    /// <summary>
    /// Producto recién agregado con varios precios vigentes: la vista abre
    /// «Seleccionar precio» (solo los de la lista, sin contraseña).
    /// </summary>
    public event Action<DetalleVenta>?
        SolicitarPrecioAlAgregar;
    
    
    
    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public VentasViewModel()
    {
        Carrito.CollectionChanged +=
            (_, _) => ActualizarTotales();

        IniciarSeguimientoPresentaciones();

        IniciarModoCaja();

        IniciarTecladoSan();

        IniciarVistaMostrador();

        IniciarCajaRapida();

        _productosService =
            new ProductosService();

        _terminalConfigurationService =
            new TerminalConfigurationService();

        _ventasService =
            new VentasService();
        
        _mercadoPagoService =
            new MercadoPagoService();

        _ticketVentaService =
            new TicketVentaService();

        _whatsAppService =
            new WhatsAppService();
        
        _productoImagenService =
            new ProductoImagenService();
        
        _clientesService =
            new ClientesService();
        
        _creditoService =
            new CreditoService();

        InicializarSinConexion();
    }


    // =========================================================
    // CARGAR CATÁLOGO
    // =========================================================

/// <summary>Cuándo se cargó el catálogo del servidor (no de la copia local).</summary>
private DateTime _catalogoServidorEn = DateTime.MinValue;

/// <summary>
/// 1.3.6: al regresar a «Nueva venta» no se vuelve a descargar el catálogo
/// (2,000+ productos) si se trajo del servidor hace menos de 10 minutos.
/// «Actualizar» lo recarga siempre.
/// </summary>
public bool CatalogoReciente =>
    _productosCatalogoCompleto.Count > 0 &&
    DateTime.Now - _catalogoServidorEn < TimeSpan.FromMinutes(10);

[RelayCommand]
public async Task CargarProductosAsync()
{
    NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar("cargar catálogo");
    EstaCargandoProductos = true;
    MensajeError = string.Empty;

    try
    {
        var configuracion =
            await _terminalConfigurationService
                .ObtenerConfiguracionAsync();

        if (configuracion is null)
        {
            MensajeError =
                "No existe una caja configurada para este equipo.";

            return;
        }

        var resultado =
            await _productosService
                .ObtenerCatalogoAsync(
                    configuracion.IdUnidadOperativa);

        Productos.Clear();

        if (resultado.Status != 1)
        {
            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultado.Message)
                    ? "No fue posible consultar el catálogo de productos."
                    : resultado.Message;

            return;
        }

        /*
         * Mostramos únicamente productos:
         *
         * - Habilitados para venta.
         * - Activos.
         * - Configurados para el Punto de Venta
         *   correspondiente a esta terminal.
         */
        // Venta sin existencia de la tienda (para vender sin conexión).
        _ventaSinExistencia =
            resultado.VentaSinExistencia;

        _limiteLineaSinExistencia =
            resultado.LimiteLinea is > 0
                ? resultado.LimiteLinea
                : null;

        _fechaCatalogo =
            resultado.DesdeCopiaLocal
                ? resultado.FechaCopiaLocal ?? DateTime.Now
                : DateTime.Now;

        if (!resultado.DesdeCopiaLocal)
        {
            _catalogoServidorEn = DateTime.Now;

            _ = AprenderConsecutivoDelServidorAsync();

            // Clientes con crédito para vender a crédito y recibir abonos sin internet.
            _ = CreditoLocal.DescargarAsync();
        }

        var productosPuntoVenta =
            resultado.Data
                .Where(p =>
                    p.AplicaVenta &&
                    p.Estatus != 3)
                .OrderBy(p =>
                    p.NombreComercial);

        _productosCatalogoCompleto.Clear();

        foreach (var producto in productosPuntoVenta)
        {
            _productosCatalogoCompleto.Add(
                producto
            );
        }

        // Primera página (respeta la búsqueda que ya estuviera escrita).
        FiltrarProductos(TextoBusqueda);

        // Renglones que ya estaban (venta recuperada): «Cambiar presentación».
        ActualizarPresentacionesCarrito();


        // =====================================================
        // CARGAR IMÁGENES EN SEGUNDO PLANO
        // =====================================================

        /*
         * No usamos await aquí.
         *
         * Queremos que los productos aparezcan inmediatamente
         * y que las fotografías se carguen poco a poco
         * sin bloquear el Punto de Venta.
         */

        _ = CargarImagenesProductosAsync();


        if (_productosCatalogoCompleto.Count == 0)
        {
            MensajeError =
                "No existen productos disponibles para este punto de venta.";
        }
    }
    catch (Exception ex)
    {
        MensajeError =
            $"No fue posible cargar los productos: {ex.Message}";
    }
    finally
    {
        EstaCargandoProductos = false;

        OnPropertyChanged(
            nameof(TieneProductosDisponibles));
    }
}


    /// <summary>
    /// Lo disponible que confirmó el servidor al agregar, cambiar o quitar
    /// un producto se refleja en la tarjeta del buscador.
    /// </summary>
    private void ActualizarExistenciaCatalogo(Producto? producto, decimal disponible)
    {
        if (producto is null || producto.IdPresentacion <= 0)
            return;

        _productosCatalogoCompleto
            .FirstOrDefault(p => p.Id == producto.Id)?
            .ActualizarExistencia(producto.IdPresentacion, disponible);
    }


    // =========================================================
    // ACTUALIZAR PRODUCTOS DESDE LA API
    // =========================================================

    [RelayCommand]
    public async Task ActualizarProductosAsync()
    {
        if (EstaCargandoProductos)
            return;

        await CargarProductosAsync();

        if (!string.IsNullOrWhiteSpace(TextoBusqueda))
        {
            FiltrarProductos(TextoBusqueda);
        }
    }






    // =========================================================
    // SELECCIONAR PRODUCTO
    // =========================================================

    [RelayCommand]
    private void SeleccionarProducto(
        ProductoCatalogo? producto)
    {
        if (producto is null)
            return;

        MensajeError = string.Empty;

        SolicitarSeleccionPresentacion?.Invoke(
            producto);
    }


    // =========================================================
    // ASEGURAR QUE EXISTA UNA VENTA
    // =========================================================

    private async Task<bool> AsegurarVentaCreadaAsync()
    {
        /*
         * Si ya tenemos una venta actual,
         * no creamos otra.
         */
        if (IdVentaActual > 0 || EsVentaSinConexion)
            return true;


        // =====================================================
        // VALIDAR TURNO
        // =====================================================

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError =
                "No existe un turno activo para realizar la venta.";

            return false;
        }


        // =====================================================
        // SIN INTERNET: LA VENTA SE HACE EN LA CAJA
        // =====================================================

        // También mientras queden ventas sin conexión por enviar: así sus
        // números de ticket (ya impresos) no chocan con los de una venta nueva.
        if (!ConexionService.EstaEnLinea ||
            VentasPendientesService.ContarPorEnviar(idCaja: PosSession.IdCaja) > 0)
        {
            IniciarVentaLocal();
            return true;
        }


        // =====================================================
        // GENERAR FOLIO
        // =====================================================

        var folio =
            GenerarFolioTemporal();
        
        
        Console.WriteLine("====================================");
        Console.WriteLine("DATOS PARA CREAR VENTA:");
        Console.WriteLine($"IdEmpresa: {PosSession.IdEmpresa}");
        Console.WriteLine($"IdUnidadOperativa: {PosSession.IdUnidadOperativa}");
        Console.WriteLine($"IdCaja: {PosSession.IdCaja}");
        Console.WriteLine($"IdTurno: {PosSession.IdTurno}");
        Console.WriteLine($"Folio: {folio}");
        Console.WriteLine("====================================");


        // =====================================================
        // REQUEST
        // =====================================================

        var request =
            new CrearVentaRequest
            {
                IdEmpresa =
                    PosSession.IdEmpresa,

                IdUnidadOperativa =
                    PosSession.IdUnidadOperativa,

                IdCaja =
                    PosSession.IdCaja,

                IdTurno =
                    PosSession.IdTurno,

                /*
                 * Por ahora:
                 * Cliente mostrador = null.
                 *
                 * Cuando conectemos clientes,
                 * aquí irá el id_cliente real.
                 */
                IdCliente =
                    ClientePosSeleccionado?.Id,

                TipoCliente =
                    ClientePosSeleccionado is null
                        ? "PUBLICO_GENERAL"
                        : "FRECUENTE",

                TipoVenta =
                    "CONTADO",

                RequiereFactura =
                    false,

                Folio =
                    folio,

                Observaciones =
                    string.Empty
            };


        // =====================================================
        // CREAR VENTA EN BACKEND
        // =====================================================

        var resultado =
            await _ventasService
                .CrearVentaAsync(request);


        if (resultado.Res != 1 ||
            resultado.Data is null)
        {
            // Se cayó el internet justo al crear la venta.
            if (!ConexionService.EstaEnLinea)
            {
                IniciarVentaLocal();
                return true;
            }

            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultado.Msg)
                    ? "No fue posible crear la venta."
                    : resultado.Msg;

            return false;
        }


        // =====================================================
        // GUARDAR VENTA ACTUAL EN MEMORIA
        // =====================================================

        IdVentaActual =
            resultado.Data.Id;

        UuidVentaActual =
            resultado.Data.Uuid;

        FolioVentaActual =
            resultado.Data.Folio;


        return true;
    }
    
    
    [RelayCommand]
    private void Cobrar()
    {
        // Ya hay un cobro abierto (F10 dos veces, o Cobrar mientras se
        // termina la venta): no se abre otro flujo encima.
        if (CobroEnCurso)
            return;

        MensajeError =
            string.Empty;

        // Caja que solo vende: F10 / COBRAR envía el ticket a otra caja.
        if (PosSession.CajaSoloVende)
        {
            _ = EnviarACobroAsync();
            return;
        }

        if (Carrito.Count == 0)
        {
            MensajeError =
                "No hay productos para cobrar.";

            return;
        }

        if (!HayVentaActiva)
        {
            MensajeError =
                "No existe una venta activa.";

            return;
        }

        if (EstaProcesandoVenta)
        {
            // Antes se ignoraba en silencio y parecía que el botón no servía.
            MensajeError =
                "Espera un momento: se está registrando el último producto. Vuelve a presionar Cobrar en un instante.";

            return;
        }

        SolicitarCobro?.Invoke();
    }


    // =========================================================
    // NUEVA VENTA ACTIVA
    // =========================================================
    //
    // Al crear o recuperar una venta, la marca de "venta finalizada"
    // de la venta anterior ya no aplica. Sin esto, después de la
    // primera venta cobrada el flujo de cobro terminaba de inmediato
    // y el botón Cobrar dejaba de responder.
    // =========================================================

    partial void OnIdVentaActualChanged(
        int value)
    {
        if (value > 0)
        {
            VentaFinalizadaCorrectamente =
                false;
        }
    }


    // =========================================================
    // AGREGAR PRESENTACIÓN
    // =========================================================

public async Task AgregarPresentacionAlCarritoAsync(
    ProductoCatalogo productoCatalogo,
    PresentacionVentaItem presentacion)
{
    NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar($"agregar {productoCatalogo.NombreComercial} ({presentacion.NombrePresentacion})");

    if (EstaProcesandoVenta)
    {
        // Los kilos ya se capturaron: que no se pierdan sin avisar.
        if (presentacion.CantidadPeso > 0m)
            MostrarAviso(
                $"No se agregó {productoCatalogo.NombreComercial} ({presentacion.CantidadPeso:0.###} {presentacion.UnidadMedida}): " +
                "la venta estaba ocupada. Agrégalo otra vez.");

        return;
    }


    MensajeError =
        string.Empty;


    // =========================================================
    // VALIDAR PRECIO
    // =========================================================

    if (!presentacion.TienePrecio)
    {
        MensajeError =
            "La presentación seleccionada no tiene un precio de venta configurado.";

        return;
    }


    // =========================================================
    // BUSCAR SI YA ESTÁ EN EL CARRITO
    // =========================================================

    var detalleExistente =
        Carrito.FirstOrDefault(item =>
            item.Producto.Id ==
                productoCatalogo.Id
            &&
            item.Producto.IdPresentacion ==
                presentacion.IdPresentacion
            &&
            // CHG-0005: las piezas de promoción van aparte.
            !item.EsPromocion);


    /*
     * Por ahora NO manejaremos aquí el incremento
     * de una línea existente.
     *
     * Eso lo conectaremos con update_detalle.php
     * en el siguiente bloque.
     */
    if (detalleExistente is not null)
    {
        /* MensajeError =
            "Esta presentación ya se encuentra en el carrito."; */
            // Por peso se suma lo capturado, no 1 kg.
            if (presentacion.CantidadPeso > 0m && detalleExistente.EstaSincronizando)
                MostrarAviso(
                    $"No se agregó {productoCatalogo.NombreComercial} ({presentacion.CantidadPeso:0.###} {presentacion.UnidadMedida}): " +
                    "ese producto se estaba guardando. Agrégalo otra vez.");
            else if (presentacion.CantidadPeso > 0m)
                await ActualizarCantidadManualAsync(
                    detalleExistente,
                    detalleExistente.Cantidad + presentacion.CantidadPeso);
            else
                _ = IncrementarCantidadAsync(detalleExistente);

        return;
    }


    // =========================================================
    // CREAR MODELO VISUAL
    // =========================================================

    var producto =
        new Producto
        {
            Id =
                productoCatalogo.Id,

            IdPresentacion =
                presentacion.IdPresentacion,

            Codigo =
                productoCatalogo.Codigo,

            CodigoBarras =
                !string.IsNullOrWhiteSpace(
                    presentacion.CodigoBarras)
                    ? presentacion.CodigoBarras
                    : productoCatalogo.CodigoBarras,

            Nombre =
                productoCatalogo.NombreComercial,

            NombrePresentacion =
                presentacion.NombrePresentacion,

            Categoria =
                string.IsNullOrWhiteSpace(
                    productoCatalogo.Categoria)
                    ? "Sin categoría"
                    : productoCatalogo.Categoria,

            Precio =
                presentacion.Precio,

            FactorConversion =
                presentacion.FactorConversion,

            UnidadMedida =
                presentacion.UnidadMedida,

            Inicial =
                ObtenerInicial(
                    productoCatalogo.NombreComercial),

            FondoHex =
                "#EFF6FF",

            ColorHex =
                "#2563EB",

            ImagenBitmap =
                productoCatalogo.ImagenBitmap
        };


    // =========================================================
    // AGREGAR INMEDIATAMENTE A LA UI
    // =========================================================

    var nuevoDetalle =
        new DetalleVenta(
            producto);

    nuevoDetalle.UnidadMedida =
        presentacion.UnidadMedida;

    // Para venta por peso, mostrar la cantidad real desde el inicio
    if (presentacion.CantidadPeso > 0m)
        nuevoDetalle.Cantidad = presentacion.CantidadPeso;

    nuevoDetalle.EstaSincronizando =
        true;


    nuevoDetalle.PropertyChanged +=
        (_, args) =>
        {
            if (
                args.PropertyName ==
                    nameof(DetalleVenta.Cantidad)
                ||
                args.PropertyName ==
                    nameof(DetalleVenta.Importe)
                ||
                args.PropertyName ==
                    nameof(DetalleVenta.PrecioUnitario))
            {
                ActualizarTotales();
            }
        };


    Carrito.Add(
        nuevoDetalle);

    // CHG-0002: es el último producto escaneado (se puede quitar sin permiso).
    RegistrarAgregado(
        nuevoDetalle,
        0m);


    /*
     * IMPORTANTE:
     *
     * Desde aquí el usuario YA ve el producto.
     *
     * No esperamos PostgreSQL para actualizar
     * la pantalla.
     */
    ActualizarTotales();


    // =========================================================
    // AHORA SINCRONIZAMOS CON EL BACKEND
    // =========================================================

    EstaProcesandoVenta =
        true;


    try
    {
        // =====================================================
        // ASEGURAR VENTA
        // =====================================================

        var ventaLista =
            await AsegurarVentaCreadaAsync();


        if (!ventaLista)
        {
            /*
             * Si ni siquiera se pudo crear/recuperar
             * la venta, revertimos la UI.
             */
            Carrito.Remove(
                nuevoDetalle);

            ActualizarTotales();

            return;
        }


        // =====================================================
        // VENTA SIN CONEXIÓN
        // =====================================================

        if (UsarVentaLocal())
        {
            if (!Carrito.Contains(nuevoDetalle))
                Carrito.Add(nuevoDetalle);

            AgregarLineaLocal(
                nuevoDetalle);

            DespuesDeAgregarNuevo(nuevoDetalle, false, presentacion.CantidadPeso > 0m);

            return;
        }


        // =====================================================
        // REQUEST DEL DETALLE
        // =====================================================

        var requestDetalle =
            new AgregarProductoVentaRequest
            {
                IdProducto =
                    producto.Id,

                IdPresentacion =
                    producto.IdPresentacion,

                CantidadComercial =
                    presentacion.CantidadPeso > 0m
                        ? presentacion.CantidadPeso
                        : 1m,

                FactorConversion =
                    producto.FactorConversion,

                PrecioUnitario =
                    producto.Precio,

                DescuentoPorcentaje =
                    0,

                DescripcionSnapshot =
                    $"{producto.Nombre} - {producto.NombrePresentacion}"
            };


        // =====================================================
        // INSERTAR EN BACKEND
        // =====================================================

        var resultadoDetalle =
            await _ventasService
                .AgregarProductoAsync(
                    IdVentaActual,
                    requestDetalle);


        // Sin precio en la tienda (409 SIN_PRECIO): el cajero lo escribe.
        resultadoDetalle =
            await ReintentarConPrecioCapturadoAsync(
                resultadoDetalle,
                requestDetalle,
                producto.Nombre,
                producto.NombrePresentacion);


        // =====================================================
        // ERROR
        // =====================================================

        // Con precio capturado no se pasa a sin conexión: sin precio
        // confirmado por el servidor el producto no se puede vender ahí.
        if ((resultadoDetalle.Res != 1 ||
             resultadoDetalle.Data is null) &&
            requestDetalle.PrecioCapturado is null &&
            !ConexionService.EstaEnLinea &&
            PasarVentaASinConexion())
        {
            // Se fue el internet al agregar: se continúa en la caja.
            if (!Carrito.Contains(nuevoDetalle))
                Carrito.Add(nuevoDetalle);

            AgregarLineaLocal(
                nuevoDetalle);

            DespuesDeAgregarNuevo(nuevoDetalle, false, presentacion.CantidadPeso > 0m);

            return;
        }

        if (resultadoDetalle.Res != 1 ||
            resultadoDetalle.Data is null)
        {
            nuevoDetalle.EstaSincronizando =
                false;

            nuevoDetalle.TieneErrorSincronizacion =
                true;


            /*
             * Como PostgreSQL rechazó la operación,
             * quitamos el producto provisional.
             *
             * Por ejemplo:
             * - existencia insuficiente
             * - producto inválido
             * - error servidor
             */
            Carrito.Remove(
                nuevoDetalle);


            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultadoDetalle.Msg)
                    ? "No fue posible agregar el producto a la venta."
                    : resultadoDetalle.Msg;


            ActualizarTotales();

            return;
        }


        // =====================================================
        // BACKEND CONFIRMÓ
        // =====================================================

        nuevoDetalle.IdDetalle =
            resultadoDetalle.Data.IdDetalle;
        
        
        // =====================================================
// PRECIO CONFIRMADO POR BACKEND
// =====================================================

        nuevoDetalle.PrecioUnitario =
            resultadoDetalle.Data.PrecioUnitario;


        nuevoDetalle.PrecioAutomatico =
            resultadoDetalle.Data.PrecioAutomatico;


        nuevoDetalle.TipoPrecioMaximo =
            resultadoDetalle.Data.TipoPrecioMaximo;


        nuevoDetalle.TipoPrecioAplicado =
            resultadoDetalle.Data.TipoPrecioAplicado;

        nuevoDetalle.Escala =
            resultadoDetalle.Data.Escala;


        nuevoDetalle.IdPrecioAplicado =
            resultadoDetalle.Data.IdPrecioAplicado;


        nuevoDetalle.TiposDisponibles =
            resultadoDetalle.Data.TiposDisponibles
            ?? new List<TipoPrecioDisponible>();


        // =====================================================
        // INVENTARIO CONFIRMADO POR BACKEND
        // =====================================================

        nuevoDetalle.ExistenciaDisponible =
            resultadoDetalle.Data.ExistenciaDisponible;

        ActualizarExistenciaCatalogo(
            nuevoDetalle.Producto,
            resultadoDetalle.Data.ExistenciaDisponible);

        // Tienda con venta sin existencia: el servidor manda el tope
        // (0 = sin tope). Si no lo manda, se calcula como siempre.
        nuevoDetalle.MaximoLinea =
            resultadoDetalle.Data.MaximoLinea
            ?? nuevoDetalle.Cantidad +
               resultadoDetalle.Data.ExistenciaDisponible;

        MostrarAviso(
            resultadoDetalle.Data.Aviso);


        // =====================================================
        // PRODUCTO SINCRONIZADO
        // =====================================================

        nuevoDetalle.TieneErrorSincronizacion =
            false;

        nuevoDetalle.EstaSincronizando =
            false;


        MensajeError =
            string.Empty;


        // Varios precios en la lista: el cajero elige con cuál entra.
        // (ESPECIAL no cuenta: al agregar no se ofrece porque pide administrador.)
        // Caja rápida: después del precio se piden las piezas o kg.
        DespuesDeAgregarNuevo(
            nuevoDetalle,
            nuevoDetalle.TiposDisponibles is { } tiposAlAgregar &&
            tiposAlAgregar.Count(t => !string.Equals(t.TipoPrecio, "ESPECIAL", StringComparison.OrdinalIgnoreCase)) > 1 &&
            !nuevoDetalle.EsPromocion,
            presentacion.CantidadPeso > 0m);
    }
    catch (Exception ex)
    {
        // =====================================================
        // REVERTIR UI SI FALLÓ LA SINCRONIZACIÓN
        // =====================================================

        Carrito.Remove(
            nuevoDetalle);


        MensajeError =
            $"Ocurrió un error al agregar el producto: {ex.Message}";


        ActualizarTotales();
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
}


// =========================================================
// CARGAR IMÁGENES DE PRODUCTOS
// =========================================================

/// <summary>Ciclo de fotos en curso (solo uno a la vez: al recargar el catálogo se cancela el anterior).</summary>
private CancellationTokenSource? _cancelacionImagenes;

private async Task CargarImagenesProductosAsync()
{
    _cancelacionImagenes?.Cancel();
    var cancelacion = new CancellationTokenSource();
    _cancelacionImagenes = cancelacion;
    var token = cancelacion.Token;

    var faltantes = 0;
    var vueltas = 0;

    // Solo las tarjetas en pantalla: cargar las fotos de todo el catálogo
    // llenaba la memoria en equipos de 4 GB.
    foreach (var producto in Productos.ToList())
    {
        if (token.IsCancellationRequested)
            return;

        // Las que ya están en memoria regresan al instante: cada tanto se
        // suelta la pantalla para que no se sienta pesada.
        if (++vueltas % 40 == 0)
            await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background);

        // =====================================================
        // PRODUCTO SIN IMAGEN O YA CARGADA
        // =====================================================

        if (producto.ImagenUrl is null || producto.ImagenBitmap is not null)
            continue;

        // Sin internet no se intenta (cada intento esperaría el tiempo límite).
        if (!ConexionService.EstaEnLinea && !ProductoImagenService.EstaEnCache(producto.ImagenUrl))
        {
            faltantes++;
            continue;
        }

        try
        {
            // =================================================
            // DESCARGAR Y DECODIFICAR (fuera de la pantalla)
            // =================================================

            var bitmap =
                await _productoImagenService
                    .CargarImagenAsync(
                        producto.ImagenUrl,
                        token
                    );


            if (bitmap is null || token.IsCancellationRequested)
                continue;


            // =================================================
            // ASIGNAR BITMAP AL PRODUCTO
            // =================================================

            producto.ImagenBitmap =
                bitmap;

            foreach (var item in Carrito)
            {
                if (item.Producto.Id == producto.Id)
                {
                    item.Producto.ImagenBitmap = bitmap;
                }
            }
        }
        catch (Exception ex)
        {
            // Una imagen dañada o inexistente NO debe impedir que el POS funcione.
            Console.WriteLine(
                $"ERROR CARGANDO IMAGEN DE PRODUCTO: {producto.NombreComercial} {producto.ImagenUrl}: {ex.Message}");
        }
    }

    if (faltantes > 0)
        Console.WriteLine($"{faltantes} fotos quedan para cuando regrese el internet.");
}

// =========================================================
// PROCESAR CÓDIGO ESCANEADO
// =========================================================

public async Task<bool> ProcesarCodigoEscaneadoAsync(
    string codigo)
{
    if (string.IsNullOrWhiteSpace(codigo))
        return false;


    codigo =
        codigo.Trim();


    MensajeError =
        string.Empty;


    // Pase de otra caja (PASE-123): se abre el ticket para cobrarlo aquí.
    var idVentaPase =
        NovaCoreESDM.Services.CobroTickets.CobroTicketsService.IdVentaDePase(codigo);

    if (idVentaPase > 0)
    {
        await TomarTicketEnviadoAsync(idVentaPase, codigo);
        return true;
    }


    // =====================================================
    // 1. BUSCAR PRIMERO POR CÓDIGO DE PRESENTACIÓN
    // =====================================================

    foreach (var producto in
             _productosCatalogoCompleto)
    {
        if (producto is null)
            continue;


        if (producto.Presentaciones is null)
            continue;


        var presentacion =
            producto.Presentaciones
                .FirstOrDefault(
                    p =>
                        p is not null
                        &&
                        p.Estatus == 1
                        &&
                        CodigoEsDePresentacion(
                            p,
                            codigo
                        )
                );


        if (presentacion is null)
            continue;


        // =================================================
        // CÓDIGO IDENTIFICA EXACTAMENTE UNA PRESENTACIÓN
        // =================================================

        /*
         * Aquí NO mostramos selector.
         *
         * Ejemplo:
         *
         * Coca Cola 600 ml
         * código = 7501234567890
         *
         * Ya sabemos exactamente qué presentación
         * escaneó el cajero.
         */

        await AgregarPresentacionEscaneadaAsync(
            producto,
            presentacion
        );


        return true;
    }


    // =====================================================
    // 2. BUSCAR POR CÓDIGO GENERAL DEL PRODUCTO
    // =====================================================

    var productoEncontrado =
        _productosCatalogoCompleto
            .FirstOrDefault(
                p =>
                    p is not null
                    &&
                    p.Estatus == 1
                    &&
                    p.AplicaVenta
                    &&
                    !string.IsNullOrWhiteSpace(
                        p.CodigoBarras
                    )
                    &&
                    string.Equals(
                        p.CodigoBarras.Trim(),
                        codigo,
                        StringComparison.OrdinalIgnoreCase
                    )
            );


    // =====================================================
    // 2b. CLAVE DEL PRODUCTO (como en el sistema anterior)
    // =====================================================

    /*
     * El cajero teclea la clave del producto (1900) y Enter:
     * se agrega la pieza, es decir, la presentación base.
     * Los empaques tienen su propio código (1900C = caja).
     */

    if (productoEncontrado is null)
    {
        var productoPorClave =
            _productosCatalogoCompleto
                .FirstOrDefault(
                    p =>
                        p is not null
                        &&
                        p.Estatus == 1
                        &&
                        p.AplicaVenta
                        &&
                        !string.IsNullOrWhiteSpace(
                            p.Codigo
                        )
                        &&
                        string.Equals(
                            p.Codigo.Trim(),
                            codigo,
                            StringComparison.OrdinalIgnoreCase
                        )
                );

        var presentacionBase =
            productoPorClave?
                .Presentaciones?
                .Where(
                    p =>
                        p is not null
                        &&
                        p.Estatus == 1
                )
                .OrderByDescending(
                    p => p.EsBase
                )
                .FirstOrDefault();

        if (
            productoPorClave is not null
            &&
            presentacionBase is not null
            &&
            (
                presentacionBase.EsBase
                ||
                productoPorClave.Presentaciones!.Count(p => p is not null && p.Estatus == 1) == 1
            )
        )
        {
            await AgregarPresentacionEscaneadaAsync(
                productoPorClave,
                presentacionBase
            );

            return true;
        }

        productoEncontrado =
            productoPorClave;
    }


    // =====================================================
    // 3. NO EXISTE EL CÓDIGO
    // =====================================================

    if (productoEncontrado is null)
    {
        MensajeError =
            $"No se encontró ningún producto con el código de barras {codigo}.";

        return false;
    }


    // =====================================================
    // 4. VALIDAR PRESENTACIONES
    // =====================================================

    if (
        productoEncontrado.Presentaciones is null
        ||
        productoEncontrado.Presentaciones.Count == 0
    )
    {
        MensajeError =
            $"El producto {productoEncontrado.NombreComercial} no tiene presentaciones configuradas.";

        return false;
    }


    var presentacionesActivas =
        productoEncontrado
            .Presentaciones
            .Where(
                p =>
                    p is not null
                    &&
                    p.Estatus == 1
            )
            .ToList();


    if (presentacionesActivas.Count == 0)
    {
        MensajeError =
            $"El producto {productoEncontrado.NombreComercial} no tiene presentaciones activas.";

        return false;
    }


    // =====================================================
    // 5. SOLO TIENE UNA PRESENTACIÓN
    // =====================================================

    if (presentacionesActivas.Count == 1)
    {
        /*
         * Si solamente existe una presentación,
         * no tiene sentido preguntarle al cajero.
         */

        await AgregarPresentacionEscaneadaAsync(
            productoEncontrado,
            presentacionesActivas[0]
        );


        return true;
    }


    // =====================================================
    // 6. TIENE VARIAS PRESENTACIONES
    // =====================================================

    /*
     * Aquí el código pertenece al producto general.
     *
     * Ejemplo:
     *
     * Coca Cola
     *
     * Presentaciones:
     *
     * - 600 ml
     * - 1.5 L
     * - 2 L
     *
     * Como no sabemos cuál quiere vender,
     * abrimos automáticamente el selector.
     */

    SolicitarSeleccionPresentacion?.Invoke(
        productoEncontrado
    );

    return true;
}


// Código principal o cualquiera de los adicionales de la presentación.
private static bool CodigoEsDePresentacion(
    PresentacionProducto presentacion,
    string codigo)
{
    if (
        !string.IsNullOrWhiteSpace(
            presentacion.CodigoBarras
        )
        &&
        string.Equals(
            presentacion.CodigoBarras.Trim(),
            codigo,
            StringComparison.OrdinalIgnoreCase
        )
    )
    {
        return true;
    }

    return presentacion.CodigosAdicionales?
        .Any(
            c =>
                !string.IsNullOrWhiteSpace(c)
                &&
                string.Equals(
                    c.Trim(),
                    codigo,
                    StringComparison.OrdinalIgnoreCase
                )
        )
        ?? false;
}


private static decimal ObtenerPrecioCatalogoPresentacion(
    PresentacionProducto presentacion)
{
    // Provisional hasta que responda el servidor: el predeterminado de la
    // sucursal (SQL 160) si viene en la copia del catálogo; si no, MENUDEO.
    var tipoSucursal = presentacion.TipoPrecioPredeterminado?.Trim();

    if (!string.IsNullOrEmpty(tipoSucursal))
    {
        var precioSucursal =
            presentacion.Precios?.FirstOrDefault(p =>
                string.Equals(p.TipoPrecio, tipoSucursal, StringComparison.OrdinalIgnoreCase) && p.Precio > 0) ??
            presentacion.PreciosUnidad?.FirstOrDefault(p =>
                string.Equals(p.TipoPrecio, tipoSucursal, StringComparison.OrdinalIgnoreCase) && p.Precio > 0);

        if (precioSucursal is not null)
            return precioSucursal.Precio;
    }

    var precioMenudeo = presentacion.Precios?
        .FirstOrDefault(p =>
            string.Equals(p.TipoPrecio, "MENUDEO", StringComparison.OrdinalIgnoreCase)
            && p.Precio > 0);

    if (precioMenudeo is not null)
        return precioMenudeo.Precio;

    var precio = presentacion.Precios?
        .Where(p => p.Precio > 0)
        .OrderByDescending(p => p.FechaInicio)
        .FirstOrDefault();

    return precio?.Precio ?? 0m;
}


// =========================================================
// AGREGAR PRESENTACIÓN DESDE ESCÁNER
// =========================================================

/// <summary>
/// La vista pide el peso (producto, presentación, precio) de un producto por
/// kilo escaneado o tecleado. null = canceló.
/// </summary>
public Func<ProductoCatalogo, PresentacionProducto, decimal, Task<decimal?>>? SolicitarPesoAlAgregar { get; set; }

private static bool EsUnidadDePeso(string? unidad) =>
    (unidad ?? string.Empty).Trim().ToUpperInvariant() is "KG" or "GRA" or "GR";


private async Task AgregarPresentacionEscaneadaAsync(
    ProductoCatalogo producto,
    PresentacionProducto presentacion)
{
    try
    {
        await AgregarPresentacionEscaneadaInternoAsync(
            producto,
            presentacion);
    }
    finally
    {
        // Mientras se pedían los kilos la venta no pasó al servidor: ahora sí.
        if (_pidiendoPeso)
        {
            _pidiendoPeso = false;
            IntentarPasarVentaAlServidor();
        }
    }
}


/// <summary>La línea normal (no de promoción) de esa presentación en el carrito.</summary>
private DetalleVenta? LineaEnCarrito(int idProducto, int idPresentacion) =>
    Carrito.FirstOrDefault(detalle =>
        detalle.Producto.Id == idProducto &&
        detalle.Producto.IdPresentacion == idPresentacion &&
        // CHG-0005: las piezas de promoción van aparte.
        !detalle.EsPromocion);


private async Task AgregarPresentacionEscaneadaInternoAsync(
    ProductoCatalogo producto,
    PresentacionProducto presentacion)
{
    // =====================================================
    // 1. ¿YA ESTÁ EN EL CARRITO?
    // =====================================================

    var detalleExistente =
        LineaEnCarrito(
            producto.Id,
            presentacion.Id);


    // =====================================================
    // 1b. POR PESO: SE PREGUNTA CUÁNTO (como desde el catálogo)
    // =====================================================
    //
    // Sin esto, teclear la clave de un producto por kilo cobraba 1 kg.
    // Caja rápida: la línea nueva ya pide los kilos después de agregarse.

    var pesoCapturado = 0m;

    if (EsUnidadDePeso(presentacion.UnidadMedida) &&
        SolicitarPesoAlAgregar is not null &&
        (!ModoCajaRapida || detalleExistente is not null))
    {
        if (EstaProcesandoVenta || detalleExistente is { EstaSincronizando: true })
        {
            MensajeError =
                "Espera un momento: se está registrando el último producto.";

            return;
        }

        _pidiendoPeso =
            true;

        pesoCapturado =
            await SolicitarPesoAlAgregar(
                producto,
                presentacion,
                detalleExistente?.PrecioUnitario
                    ?? ObtenerPrecioCatalogoPresentacion(presentacion))
            ?? 0m;

        // Canceló: no se agrega nada.
        if (pesoCapturado <= 0m)
            return;

        // La venta pudo recargarse mientras se escribían los kilos: se busca
        // otra vez la línea; si ya no está, entra como nueva con su peso.
        detalleExistente =
            LineaEnCarrito(
                producto.Id,
                presentacion.Id);

        if (EstaProcesandoVenta || detalleExistente is { EstaSincronizando: true })
        {
            MostrarAviso(
                $"No se agregó {producto.NombreComercial} ({pesoCapturado:0.###} {presentacion.UnidadMedida}): " +
                "la venta estaba ocupada. Agrégalo otra vez.");

            return;
        }

        if (detalleExistente is not null)
        {
            await ActualizarCantidadManualAsync(
                detalleExistente,
                detalleExistente.Cantidad + pesoCapturado);

            return;
        }
    }


    // =====================================================
    // 2. YA EXISTE → AUMENTAR CANTIDAD
    // =====================================================

    if (detalleExistente is not null)
    {
        /*
         * No resolvemos ningún precio aquí.
         *
         * IncrementarCantidadAsync envía la nueva cantidad
         * al backend y update_detalle.php decide:
         *
         * - El nivel correspondiente.
         * - El precio unitario.
         * - El siguiente nivel.
         *
         * respetando además si la línea está automática
         * o tiene un precio manual.
         */

        await IncrementarCantidadAsync(
            detalleExistente
        );


        return;
    }


    // =====================================================
    // 3. VALIDAR PRESENTACIÓN
    // =====================================================

    if (presentacion.Id <= 0)
    {
        MensajeError =
            "La presentación escaneada no es válida.";

        return;
    }


    // =====================================================
    // 4. CONVERTIR A PresentacionVentaItem
    // =====================================================

    /*
     * IMPORTANTE:
     *
     * Ya NO buscamos:
     *
     * MENUDEO
     * MAYOREO
     * DISTRIBUIDOR
     * etc.
     *
     * Tampoco intentamos calcular cuál es el nivel base.
     *
     * Esa información pertenece a:
     *
     * tm_productos_reglas_precios
     * +
     * tm_productos_precios
     *
     * y la resuelve detalle.php.
     *
     *
     * Precio = 0 aquí es únicamente un valor provisional.
     *
     * En cuanto detalle.php confirma la inserción,
     * AgregarPresentacionAlCarritoAsync sustituye
     * PrecioUnitario por el precio oficial devuelto
     * por el backend.
     *
     * Si la presentación tiene una configuración inválida
     * de precios, detalle.php rechazará la operación y
     * mostrará el mensaje correspondiente.
     */

    var presentacionVenta =
        new PresentacionVentaItem
        {
            IdPresentacion =
                presentacion.Id,

            NombrePresentacion =
                presentacion.NombrePresentacion,

            UnidadMedida =
                presentacion.UnidadMedida,

            FactorConversion =
                presentacion.FactorConversion,

            CodigoBarras =
                presentacion.CodigoBarras,

            Precio =
                ObtenerPrecioCatalogoPresentacion(presentacion),

            CantidadPeso =
                pesoCapturado,

            /*
             * Permitimos llegar al backend para que sea
             * éste quien valide la configuración real.
             */
            TienePrecio =
                true
        };


    // =====================================================
    // 5. AGREGAR AL CARRITO
    // =====================================================

    await AgregarPresentacionAlCarritoAsync(
        producto,
        presentacionVenta
    );
}


// =========================================================
// CAMBIAR PRECIO
// =========================================================

// CHG-0002: la operación en curso la autorizó un administrador con internet.
private bool _quitarAutorizadoEnServidor;

// Motivo que dio el cajero al quitar un producto anterior (SQL 233).
private string? _quitarMotivo;
private string? _quitarMotivoDetalle;


[RelayCommand]
private void CambiarPrecio(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    if (detalle.EstaSincronizando)
        return;

    if (detalle.IdDetalle <= 0)
    {
        MensajeError =
            "El producto todavía no está sincronizado.";

        return;
    }

    SolicitarCambioPrecio?.Invoke(
        detalle);
}





[RelayCommand]
private void EditarCantidad(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;


    if (detalle.EstaSincronizando)
    {
        MensajeError =
            "Espera un momento mientras se actualiza el producto.";

        return;
    }


    if (
        detalle.IdDetalle <= 0 ||
        !HayVentaActiva
    )
    {
        MensajeError =
            "El producto todavía no está listo para modificar.";

        return;
    }


    MensajeError =
        string.Empty;


    SolicitarEditarCantidad?.Invoke(
        detalle);
}




// =========================================================
// APLICAR RESPUESTA DEL BACKEND AL DETALLE
// =========================================================
//
// Centralizamos aquí toda la información que devuelve
// update_detalle.php.
//
// De esta forma:
//
// - Incrementar cantidad
// - Disminuir cantidad
// - Editar cantidad
// - Precio manual
// - Regresar a automático
//
// actualizan exactamente las mismas propiedades.
//
// El backend sigue siendo la autoridad del precio.
// =========================================================

private void AplicarActualizacionDetalle(
    DetalleVenta detalle,
    ActualizarCantidadVentaResponse resultado)
{
    if (detalle is null)
        return;


    // =====================================================
    // DETALLE GUARDADO
    // =====================================================

    if (resultado.Data?.Detalle is not null)
    {
        var detalleBackend =
            resultado.Data.Detalle;


        detalle.Cantidad =
            detalleBackend.CantidadComercial;


        detalle.PrecioUnitario =
            detalleBackend.PrecioUnitario;


        detalle.PrecioAutomatico =
            detalleBackend.PrecioAutomatico;


        detalle.TipoPrecioMaximo =
            detalleBackend.TipoPrecioMaximo;


        detalle.TipoPrecioAplicado =
            detalleBackend.TipoPrecioAplicado;

        detalle.Escala =
            resultado.Data?.Escala;


        detalle.IdPrecioAplicado =
            detalleBackend.IdPrecioAplicado;
    }


    // =====================================================
    // INFORMACIÓN COMPLETA DEL PRECIO
    // =====================================================

    if (resultado.Data?.Precio is not null)
    {
        var precio =
            resultado.Data.Precio;


        detalle.PrecioAutomatico =
            precio.PrecioAutomatico;


        detalle.TipoPrecioMaximo =
            precio.TipoPrecioMaximo;


        detalle.TipoPrecioAplicado =
            precio.TipoPrecioAplicado;


        detalle.IdPrecioAplicado =
            precio.IdPrecioAplicado;


        detalle.PrecioUnitario =
            precio.PrecioUnitario;


        detalle.TiposDisponibles =
            precio.TiposDisponibles
            ?? new List<TipoPrecioDisponible>();
        
    }


    // =====================================================
    // INVENTARIO
    // =====================================================

    if (resultado.Data?.Inventario is not null)
    {
        detalle.ExistenciaDisponible =
            resultado.Data
                .Inventario
                .ExistenciaDisponible;

        ActualizarExistenciaCatalogo(
            detalle.Producto,
            resultado.Data.Inventario.ExistenciaDisponible);


        detalle.MaximoLinea =
            resultado.Data
                .Inventario
                .MaximoLinea;
    }


    // Aviso del servidor (por ejemplo, se vendió sin existencia).
    MostrarAviso(
        resultado.Aviso);


    // =====================================================
    // ACTUALIZAR TOTALES
    // =====================================================

    ActualizarTotales();
}





    // =========================================================
    // INCREMENTAR CANTIDAD
    // =========================================================

    /*
     * IMPORTANTE:
     *
     * Por ahora este botón solamente modifica
     * el carrito local.
     *
     * En el siguiente paso lo sincronizaremos
     * también con tr_pos_ventas_detalle.
     */
[RelayCommand]
private async Task IncrementarCantidadAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    // CHG-0005: a la pieza de promoción no se le suman piezas.
    if (detalle.EsPromocion)
    {
        MensajeError =
            "Para regalar más piezas usa «Producto gratis» en la línea normal.";

        return;
    }

    var cantidadAntes =
        detalle.Cantidad;

    await IncrementarCantidadSinRegistroAsync(
        detalle);

    // CHG-0002: las piezas recién sumadas son "lo último agregado".
    if (detalle.Cantidad > cantidadAntes)
        RegistrarAgregado(
            detalle,
            cantidadAntes);
}


private async Task IncrementarCantidadSinRegistroAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    if (detalle.EstaSincronizando)
        return;

    if (detalle.IdDetalle <= 0 ||
        !HayVentaActiva)
    {
        MensajeError =
            "El producto todavía no está listo para modificar.";

        return;
    }


    MensajeError =
        string.Empty;


    if (UsarVentaLocal())
    {
        CambiarCantidadLocal(
            detalle,
            detalle.Cantidad + 1);

        return;
    }


    var cantidadAnterior =
        detalle.Cantidad;

    var cantidadNueva =
        cantidadAnterior + 1;


    // =========================================================
    // UI OPTIMISTA
    // =========================================================

    detalle.Cantidad =
        cantidadNueva;

    ActualizarTotales();

    detalle.EstaSincronizando =
        true;


    try
    {
        var resultado =
            await _ventasService
                .ActualizarCantidadProductoAsync(
                    IdVentaActual,
                    detalle.IdDetalle,
                    cantidadNueva,
                    _quitarAutorizadoEnServidor,
                    _quitarMotivo,
                    _quitarMotivoDetalle);


        if (resultado.Res == 1)
        {
            AplicarActualizacionDetalle(
                detalle,
                resultado);


            MensajeError =
                string.Empty;


            return;
        }


        // =====================================================
        // BACKEND RECHAZÓ
        // =====================================================

        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();

        MensajeError =
            string.IsNullOrWhiteSpace(resultado.Msg)
                ? "No fue posible aumentar la cantidad."
                : resultado.Msg;
    }
    catch (Exception ex)
    {
        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();

        MensajeError =
            $"No fue posible aumentar la cantidad: {ex.Message}";
    }
    finally
    {
        detalle.EstaSincronizando =
            false;
    }
}
    
    
    
    
[RelayCommand]
public async Task CargarVentaActualAsync()
{
    NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar("cargar venta actual");
    MensajeError = string.Empty;

    if (!PosSession.TieneTurnoActivo)
        return;

    // Ticket enviado que se cobra aparte: solo esa venta, nunca la del disco.
    if (IdVentaACobrar > 0 && !ConexionService.EstaEnLinea)
        return;

    // Venta sin conexión en curso, o recuperada del disco (apagón).
    if (IdVentaACobrar <= 0 && (EsVentaSinConexion || RecuperarVentaLocal()))
    {
        IntentarPasarVentaAlServidor();
        return;
    }

    // Sin internet no hay venta del servidor que recuperar.
    if (!ConexionService.EstaEnLinea)
        return;

    try
    {
        var resultado =
            await _ventasService
                .ObtenerVentaActualAsync(
                    PosSession.IdTurno,
                    IdVentaACobrar > 0 ? IdVentaACobrar
                        : _idVentaEnCursoAMostrar > 0 ? _idVentaEnCursoAMostrar
                        : null
                );

        if (resultado.Res != 1)
        {
            MensajeError =
                string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible recuperar la venta actual."
                    : resultado.Msg;

            return;
        }

        PagoSinConfirmar =
            false;

        // No existe venta pendiente (o es un borrador que se abandonó
        // cuando se fue el internet y está por cancelarse).
        if (resultado.Data?.Venta is null ||
            VentasPendientesService
                .ObtenerBorradoresAbandonados()
                .Contains(resultado.Data.Venta.Id))
        {
            EnvioActual = null;
            IdVentaActual = 0;
            UuidVentaActual = string.Empty;
            FolioVentaActual = string.Empty;
            MontoPagadoActual = 0m;
            SaldoActual = 0m;

            Carrito.Clear();

            ActualizarTotales();

            return;
        }

        var venta =
            resultado.Data.Venta;

        IdVentaActual =
            venta.Id;

        // Datos del pedido si vino de otra caja (o se conservan los de
        // «Cobro de tickets» si el servidor todavía no manda "envio").
        AsignarEnvio(venta.Id, resultado.Data.Envio ?? venta.Envio);

        UuidVentaActual =
            venta.Uuid;

        FolioVentaActual =
            venta.Folio;

        MontoPagadoActual =
            venta.MontoPagado;

        SaldoActual =
            venta.Saldo;
        
        // Venta ya pagada que quedó pendiente de finalizar: primero se
        // cargan sus productos (para el ticket y para que la pantalla
        // muestre la venta real) y al final se intenta terminarla.
        var pagadaPendienteDeFinalizar =
            venta.Estado.Equals(
                "BORRADOR",
                StringComparison.OrdinalIgnoreCase
            )
            &&
            venta.Total > 0
            &&
            venta.MontoPagado >= venta.Total
            &&
            venta.Saldo <= 0;
        
        
        
        

        Carrito.Clear();

        GuardarUbicaciones(resultado.Data.Detalles);

        foreach (var detalle in resultado.Data.Detalles)
        {
            var catalogo =
                _productosCatalogoCompleto.Find(p => p.Id == detalle.IdProducto)
                ?? System.Linq.Enumerable.FirstOrDefault(Productos, p => p.Id == detalle.IdProducto);

            var producto =
                new Producto
                {
                    Id =
                        detalle.IdProducto,

                    IdPresentacion =
                        detalle.IdPresentacion,

                    Codigo =
                        detalle.Codigo,

                    CodigoBarras =
                        !string.IsNullOrWhiteSpace(
                            detalle.PresentacionCodigoBarras)
                            ? detalle.PresentacionCodigoBarras
                            : detalle.CodigoBarras,

                    Nombre =
                        detalle.NombreComercial,

                    NombrePresentacion =
                        detalle.NombrePresentacion,

                    Categoria =
                        "Sin categoría",

                    Precio =
                        detalle.PrecioUnitario,

                    FactorConversion =
                        detalle.FactorConversion,

                    UnidadMedida =
                        detalle.UnidadMedida,

                    Inicial =
                        ObtenerInicial(
                            detalle.NombreComercial),

                    FondoHex =
                        "#EFF6FF",

                    ColorHex =
                        "#2563EB",

                    ImagenBitmap =
                        catalogo?.ImagenBitmap
                };

            var nuevoDetalle =
                new DetalleVenta(
                    producto,
                    detalle.IdDetalle
                );

            nuevoDetalle.UnidadMedida =
                detalle.UnidadMedida;

            nuevoDetalle.Cantidad =
                detalle.CantidadComercial;
            
            
            // =====================================================
            // RECUPERAR ESTADO DEL PRECIO
            // =====================================================

            nuevoDetalle.PrecioUnitario =
                detalle.PrecioUnitario;

            nuevoDetalle.PrecioAutomatico =
                detalle.PrecioAutomatico;

            nuevoDetalle.TipoPrecioMaximo =
                detalle.TipoPrecioMaximo;

            nuevoDetalle.TipoPrecioAplicado =
                detalle.TipoPrecioAplicado;

            nuevoDetalle.Escala =
                detalle.Escala;

            nuevoDetalle.IdPrecioAplicado =
                detalle.IdPrecioAplicado;

            nuevoDetalle.PromocionNombre =
                detalle.PromocionNombre;
            
            
            nuevoDetalle.ExistenciaDisponible =
                detalle.ExistenciaDisponible;

            nuevoDetalle.MaximoLinea =
                detalle.MaximoLinea;
            

            nuevoDetalle.PropertyChanged +=
                (_, args) =>
                {
                    if (
                        args.PropertyName ==
                        nameof(DetalleVenta.Cantidad)
                        ||
                        args.PropertyName ==
                        nameof(DetalleVenta.Importe)
                        ||
                        args.PropertyName ==
                        nameof(DetalleVenta.PrecioUnitario))
                    {
                        ActualizarTotales();
                    }
                };

            Carrito.Add(
                nuevoDetalle);
        }

        ActualizarTotales();

        // =========================================================
        // RECUPERAR VENTA PAGADA PENDIENTE DE FINALIZAR
        // =========================================================

        if (pagadaPendienteDeFinalizar)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "VENTA PAGADA PENDIENTE DE FINALIZAR");

            Console.WriteLine(
                $"ID Venta: {venta.Id}");

            Console.WriteLine(
                $"Total: {venta.Total}");

            Console.WriteLine(
                $"Pagado: {venta.MontoPagado}");

            Console.WriteLine(
                $"Saldo: {venta.Saldo}");

            Console.WriteLine(
                "Intentando finalizar automáticamente...");

            Console.WriteLine(
                "====================================");


            var finalizada =
                await FinalizarVentaAsync();


            if (finalizada)
            {
                Console.WriteLine(
                    "Venta pendiente recuperada y finalizada correctamente.");

                return;
            }


            // Si falla otra vez, NO cobramos de nuevo
            // y tampoco permitimos modificar el carrito.
            MensajeError =
                string.IsNullOrWhiteSpace(MensajeError)
                    ? "La venta ya está pagada, pero está pendiente de finalizar. Intente nuevamente."
                    : MensajeError;

            return;
        }
    }
    catch (Exception ex)
    {
        MensajeError =
            $"No fue posible recuperar la venta actual: {ex.Message}";
    }
}



public async Task ActualizarCantidadManualAsync(
    DetalleVenta detalle,
    decimal cantidadNueva)
{
    if (detalle is null || cantidadNueva <= 0)
        return;

    var cantidadAntes =
        detalle.Cantidad;

    if (cantidadNueva == cantidadAntes)
        return;

    // Subir la cantidad: las piezas nuevas son "lo último agregado".
    if (cantidadNueva > cantidadAntes)
    {
        // CHG-0005: a la pieza de promoción no se le suman piezas.
        if (detalle.EsPromocion)
        {
            MensajeError =
                "Para regalar más piezas usa «Producto gratis» en la línea normal.";

            return;
        }

        await ActualizarCantidadManualConPermisoAsync(
            detalle,
            cantidadNueva);

        if (detalle.Cantidad == cantidadNueva)
            RegistrarAgregado(
                detalle,
                cantidadAntes);

        return;
    }

    // CHG-0002: bajar un producto anterior pide autorización.
    var permiso =
        await PedirPermisoQuitarAsync(
            detalle,
            cantidadNueva);

    if (permiso is null)
        return;

    _quitarAutorizadoEnServidor =
        permiso.AutorizadoEnServidor;

    _quitarMotivo =
        permiso.Motivo;

    _quitarMotivoDetalle =
        permiso.MotivoDetalle;

    try
    {
        await ActualizarCantidadManualConPermisoAsync(
            detalle,
            cantidadNueva);

        if (Carrito.Contains(detalle) &&
            detalle.Cantidad < cantidadAntes)
        {
            RegistrarQuitado(
                detalle,
                cantidadAntes - detalle.Cantidad,
                permiso);
        }
    }
    finally
    {
        _quitarAutorizadoEnServidor =
            false;

        _quitarMotivo =
            null;

        _quitarMotivoDetalle =
            null;

        await CerrarPermisoAsync(
            permiso);
    }
}


private async Task ActualizarCantidadManualConPermisoAsync(
    DetalleVenta detalle,
    decimal cantidadNueva)
{
    if (detalle is null)
        return;


    if (cantidadNueva <= 0)
        return;


    if (detalle.EstaSincronizando)
        return;


    if (
        detalle.IdDetalle <= 0 ||
        !HayVentaActiva
    )
    {
        MensajeError =
            "El producto todavía no está listo para modificar.";

        return;
    }


    if (UsarVentaLocal())
    {
        CambiarCantidadLocal(
            detalle,
            cantidadNueva);

        return;
    }


    var cantidadAnterior =
        detalle.Cantidad;


    if (cantidadNueva == cantidadAnterior)
        return;


    // =========================================================
    // UI OPTIMISTA
    // =========================================================

    detalle.Cantidad =
        cantidadNueva;

    detalle.EstaSincronizando =
        true;

    ActualizarTotales();


    try
    {
        var resultado =
            await _ventasService
                .ActualizarCantidadProductoAsync(
                    IdVentaActual,
                    detalle.IdDetalle,
                    cantidadNueva,
                    _quitarAutorizadoEnServidor,
                    _quitarMotivo,
                    _quitarMotivoDetalle);


        if (resultado.Res == 1)
        {
            AplicarActualizacionDetalle(
                detalle,
                resultado);


            MensajeError =
                string.Empty;


            return;
        }


        // =====================================================
        // BACKEND RECHAZÓ
        // =====================================================

        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();


        MensajeError =
            string.IsNullOrWhiteSpace(resultado.Msg)
                ? "No fue posible actualizar la cantidad."
                : resultado.Msg;
    }
    catch (Exception ex)
    {
        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();


        MensajeError =
            $"No fue posible actualizar la cantidad: {ex.Message}";
    }
    finally
    {
        detalle.EstaSincronizando =
            false;
    }
}



// =========================================================
// REGISTRO DE PAGO
// =========================================================

// =========================================================
// PAGO SIN CONFIRMAR: VERIFICAR ANTES DE COBRAR OTRA VEZ
// =========================================================
//
// El endpoint de pagos no admite clave de idempotencia: si un pago
// terminó sin respuesta confirmada (timeout, red, respuesta ilegible)
// pudo haber quedado registrado. Antes de CUALQUIER cobro nuevo de la
// venta se recarga del servidor (MontoPagadoActual / saldo reales) y
// la marca se quita solo si la recarga salió bien.
// =========================================================

/// <summary>
/// true = se puede cobrar. false = no se pudo verificar el último pago
/// (el motivo queda en MensajeError) y NO se debe cobrar.
/// </summary>
public async Task<bool> VerificarPagoSinConfirmarAsync()
{
    if (!PagoSinConfirmar)
        return true;

    // Venta en la caja: sus pagos son locales, la marca no le aplica
    // (UsarVentaLocal no deja pasar a la caja una venta con pago dudoso).
    if (EsVentaSinConexion)
        return true;

    if (!ConexionService.EstaEnLinea)
    {
        MensajeError =
            "El último pago no se pudo confirmar porque se fue el internet. No vuelvas a cobrar: cuando regrese la conexión la venta se recupera sola.";

        return false;
    }

    try
    {
        // Solo la quita si el servidor respondió la venta (Res == 1).
        await CargarVentaActualAsync();
    }
    catch (Exception ex)
    {
        Console.WriteLine($"VERIFICAR PAGO SIN CONFIRMAR: {ex.Message}");
    }

    if (PagoSinConfirmar)
    {
        MensajeError =
            "No se pudo confirmar si el último pago quedó registrado y no fue posible consultar la venta. " +
            "No vuelvas a cobrar: revisa los pagos de la venta e intenta de nuevo en un momento.";

        return false;
    }

    return true;
}


public async Task<bool> RegistrarPagoEfectivoAsync(
    decimal importeAplicado,
    decimal recibido,
    decimal cambio)
{
    if (PagoSinConfirmar && !ConexionService.EstaEnLinea)
    {
        MensajeError =
            "El último pago no se pudo confirmar porque se fue el internet. No vuelvas a cobrar: cuando regrese la conexión la venta se recupera sola.";

        return false;
    }

    if (UsarVentaLocal())
    {
        if (EstaProcesandoVenta)
            return false;

        EstaProcesandoVenta =
            true;

        try
        {
            return await CobrarEfectivoLocalAsync(
                importeAplicado,
                recibido,
                cambio);
        }
        finally
        {
            EstaProcesandoVenta =
                false;
        }
    }


    // Sin internet y la venta no puede pasar a la caja: no se intenta el
    // cobro (MensajeError ya trae el motivo).
    if (!ConexionService.EstaEnLinea)
        return false;


    if (IdVentaActual <= 0)
    {
        MensajeError =
            "No existe una venta activa.";

        return false;
    }


    if (importeAplicado <= 0)
    {
        MensajeError =
            "El importe del pago no es válido.";

        return false;
    }


    // Con internet también: el último pago pudo haber quedado registrado.
    if (PagoSinConfirmar)
    {
        MensajeError =
            "El último pago no se pudo confirmar. Vuelve a presionar Cobrar para verificar la venta antes de cobrar otra vez.";

        return false;
    }


    if (EstaProcesandoVenta)
        return false;


    EstaProcesandoVenta =
        true;

    MensajeError =
        string.Empty;


    try
    {
        UltimoMontoRecibido =
            recibido;

        UltimoCambio =
            cambio;


        var request =
            new RegistrarPagoRequest
            {
                IdFormaPago =
                    FormasPagoPos.Efectivo,

                IdBanco =
                    null,

                IdTpvBancaria =
                    null,

                Importe =
                    importeAplicado,

                Referencia =
                    string.Empty,

                Autorizacion =
                    string.Empty
            };


        var resultado =
            await _ventasService
                .RegistrarPagoAsync(
                    IdVentaActual,
                    request
                );


        if (
            resultado.Res != 1 ||
            resultado.Data is null
        )
        {
            if (!ConexionService.EstaEnLinea)
            {
                // No se sabe si el servidor alcanzó a registrar el pago.
                PagoSinConfirmar =
                    true;

                MensajeError =
                    "Se fue el internet al registrar el pago y no se pudo confirmar. No vuelvas a cobrar: cuando regrese la conexión la venta se recupera sola.";

                return false;
            }

            // Sin respuesta confirmada (timeout, respuesta ilegible...):
            // antes del siguiente cobro se recarga la venta del servidor.
            PagoSinConfirmar =
                true;

            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultado.Msg
                )
                    ? "No fue posible registrar el pago."
                    : resultado.Msg;

            return false;
        }


        PagoSinConfirmar =
            false;

        if (_idVentaEfectivoTicket != IdVentaActual)
        {
            _idVentaEfectivoTicket = IdVentaActual;
            _efectivoRecibidoTicket = 0m;
            _cambioTicket = 0m;
        }

        _efectivoRecibidoTicket += recibido > 0m ? recibido : importeAplicado;
        _cambioTicket += cambio > 0m ? cambio : 0m;

        MontoPagadoActual =
            resultado.Data.MontoPagado;

        SaldoActual =
            resultado.Data.Saldo;


        // =====================================================
        // ABRIR CAJÓN (Siempre que se registre efectivo)
        // =====================================================

        try
        {
            var cajonAbierto =
                await _printerService
                    .AbrirCajonAsync();


            if (cajonAbierto)
            {
                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "CAJÓN DE EFECTIVO ABIERTO");

                Console.WriteLine(
                    $"Recibido: ${recibido:N2}");

                Console.WriteLine(
                    $"Cambio: ${cambio:N2}");

                Console.WriteLine(
                    "====================================");
            }
            else
            {
                Console.WriteLine(
                    "El pago fue registrado, pero el cajón no confirmó la apertura."
                );
            }
        }
        catch (Exception exCajon)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "PAGO REGISTRADO, PERO FALLÓ LA APERTURA DEL CAJÓN:");

            Console.WriteLine(
                exCajon.Message);

            Console.WriteLine(
                "====================================");
        }


        // =====================================================
        // VALIDAR SI LA VENTA QUEDÓ TOTALMENTE PAGADA
        // =====================================================

        if (resultado.Data.PagoCompleto || resultado.Data.Saldo <= 0)
        {
            var finalizada =
                await FinalizarVentaAsync();

            if (!finalizada)
            {
                return false;
            }
        }
        else
        {
            MensajeError =
                string.Empty;
        }


        return true;
    }
    catch (Exception ex)
    {
        // No se sabe si el pago quedó: se verifica antes de volver a cobrar.
        PagoSinConfirmar =
            true;

        MensajeError =
            $"No fue posible registrar el pago: {ex.Message}";

        return false;
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
}


// =========================================================
// REGISTRO DE PAGO POR TRANSFERENCIA
// =========================================================

/// <summary>Todas las transferencias de la venta fueron depósito.</summary>
private bool EsTodoDeposito(decimal transferencias, decimal depositosServidor)
{
    var deposito = depositosServidor > 0m
        ? depositosServidor
        : (_idVentaCuentasTransferencia == IdVentaActual ? _depositoTicket : 0m);
    return transferencias > 0m && deposito >= transferencias;
}


public async Task<bool> RegistrarPagoTransferenciaAsync(
    decimal importeAplicado,
    CuentaTransferencia? cuenta = null,
    string? nombreCliente = null,
    bool esDeposito = false)
{
    var palabra = esDeposito ? "el depósito" : "la transferencia";

    if (BloquearSinConexion(esDeposito ? "cobrar con depósito" : "cobrar con transferencia"))
        return false;


    if (IdVentaActual <= 0)
    {
        MensajeError =
            "No existe una venta activa.";

        return false;
    }


    if (importeAplicado <= 0)
    {
        MensajeError =
            "El importe del pago no es válido.";

        return false;
    }


    if (PagoSinConfirmar)
    {
        MensajeError =
            "El último pago no se pudo confirmar. Vuelve a presionar Cobrar para verificar la venta antes de cobrar otra vez.";

        return false;
    }


    if (EstaProcesandoVenta)
        return false;


    EstaProcesandoVenta =
        true;

    MensajeError =
        string.Empty;


    try
    {
        // =====================================================
        // CREAR PAGO
        // =====================================================

        var request =
            new RegistrarPagoRequest
            {
                IdFormaPago =
                    FormasPagoPos.Transferencia,

                // Cuenta de Catálogos › Bancos a la que transfirió el cliente.
                IdBanco =
                    cuenta is { Id: > 0 } ? cuenta.Id : null,

                IdTpvBancaria =
                    null,

                Importe =
                    importeAplicado,

                // La cuenta y quién transfirió (el servidor guarda la
                // referencia; la reimpresión saca de ahí el nombre).
                Referencia =
                    TransferenciaReferencia.Armar(cuenta?.TextoCorto, nombreCliente),

                Autorizacion =
                    string.Empty,

                TipoTransferencia =
                    esDeposito ? FormasPagoPos.TipoDeposito : FormasPagoPos.TipoTransferencia,

                NombreOrdenante =
                    string.IsNullOrWhiteSpace(nombreCliente) ? null : nombreCliente.Trim()
            };


        // =====================================================
        // REGISTRAR PAGO EN BACKEND
        // =====================================================

        var resultado =
            await _ventasService
                .RegistrarPagoAsync(
                    IdVentaActual,
                    request
                );


        // =====================================================
        // VALIDAR RESPUESTA
        // =====================================================

        if (
            resultado.Res != 1 ||
            resultado.Data is null
        )
        {
            // Pudo quedar registrada sin que llegara la respuesta: antes
            // del siguiente cobro se recarga la venta del servidor.
            PagoSinConfirmar =
                true;

            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultado.Msg
                )
                    ? $"No fue posible registrar {palabra}."
                    : resultado.Msg;

            return false;
        }


        PagoSinConfirmar =
            false;


        MontoPagadoActual =
            resultado.Data.MontoPagado;

        SaldoActual =
            resultado.Data.Saldo;

        if (_idVentaCuentasTransferencia != IdVentaActual)
        {
            _idVentaCuentasTransferencia = IdVentaActual;
            _cuentasTransferenciaTicket.Clear();
            _clientesTransferenciaTicket.Clear();
            _depositoTicket = 0m;
        }

        if (esDeposito)
            _depositoTicket += importeAplicado;

        if (cuenta is not null)
            _cuentasTransferenciaTicket.Add(cuenta.TextoCorto);

        if (!string.IsNullOrWhiteSpace(nombreCliente))
            _clientesTransferenciaTicket.Add(nombreCliente.Trim());


        // =====================================================
        // VALIDAR SI LA VENTA QUEDÓ TOTALMENTE PAGADA
        // =====================================================

        if (resultado.Data.PagoCompleto || resultado.Data.Saldo <= 0)
        {
            var finalizada =
                await FinalizarVentaAsync();

            if (!finalizada)
            {
                /*
                 * IMPORTANTE:
                 *
                 * El pago YA quedó registrado.
                 *
                 * Si la finalización falla, NO debemos registrar
                 * nuevamente la transferencia automáticamente.
                 *
                 * La venta podrá recuperarse posteriormente.
                 */

                return false;
            }
        }
        else
        {
            MensajeError =
                string.Empty;
        }


        // =====================================================
        // VENTA TERMINADA
        // =====================================================

        return true;
    }
    catch (Exception ex)
    {
        PagoSinConfirmar =
            true;

        MensajeError =
            $"No fue posible registrar {palabra}: {ex.Message}";

        return false;
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
}




// =========================================================
// PAGO CON TERMINAL EXTERNA (CAPTURA DEL VOUCHER)
// =========================================================
//
// Terminal bancaria no conectada al punto de venta: el cajero cobra en
// ella y captura la autorización. Con internet se registra en el
// servidor; sin internet se guarda en la caja y se envía con la venta.
// =========================================================

public static string ReferenciaTarjetaExterna(string ultimosDigitos, bool sinConexion)
{
    var origen = sinConexion ? "TERMINAL EXTERNA, SIN CONEXION" : "TERMINAL EXTERNA";

    return string.IsNullOrWhiteSpace(ultimosDigitos)
        ? origen
        : $"TARJETA ****{ultimosDigitos.Trim()} ({origen})";
}


public async Task<bool> RegistrarPagoTarjetaExternaAsync(
    decimal importe,
    bool esDebito,
    string autorizacion,
    string ultimosDigitos,
    NovaCoreESDM.Models.Ventas.TerminalBancariaCaja? terminal = null,
    string? nombreCliente = null)
{
    // Con terminal del catálogo, la referencia lo dice ("BBVA AFIL ***8793").
    var prefijo = terminal is null ? string.Empty : $"{terminal.TextoCorto} · ";

    // El detalle va al ticket ANTES de registrar: si este pago completa la
    // venta, el ticket se arma dentro del registro. Si no quedó, se quita.
    var lineaTicket = AgregarPagoTarjetaTicket(terminal, autorizacion, ultimosDigitos, importe, esDebito,
        nombreCliente: nombreCliente);
    var registrado = false;

    var ok = await RegistrarPagoTarjetaAsync(
        esDebito ? FormasPagoPos.TarjetaDebito : FormasPagoPos.TarjetaCredito,
        importe,
        prefijo + ReferenciaTarjetaExterna(ultimosDigitos, sinConexion: false),
        prefijo + ReferenciaTarjetaExterna(ultimosDigitos, sinConexion: true),
        autorizacion,
        alRegistrar: () => registrado = true,
        idTpvBancaria: terminal?.IdTpvBancaria,
        nombreCliente: nombreCliente);

    if (!registrado)
        QuitarPagoTarjetaTicket(lineaTicket);

    return ok;
}


// =========================================================
// PAGO CON TERMINAL BANCARIA DEL EQUIPO (Configuración > Terminales)
// =========================================================
//
// Se llama SOLO cuando la terminal aprobó el cobro (directo) o el
// cajero capturó las terminaciones (manual). Usa el mismo registro que
// la terminal externa, así que también funciona sin internet: el cobro
// directo viaja por la red local y el pago se guarda en la caja.
// =========================================================

public async Task<bool> RegistrarPagoTarjetaAsync(
    NovaCoreESDM.Models.TerminalPago.ResultadoCobroTarjeta cobro)
{
    if (!cobro.Aprobado || cobro.Importe <= 0)
    {
        MensajeError =
            "El cobro con tarjeta no está aprobado.";

        return false;
    }

    var nombre = string.IsNullOrWhiteSpace(cobro.NombreTerminal)
        ? "TERMINAL"
        : cobro.NombreTerminal.Trim().ToUpperInvariant();

    var referencia = cobro.EsDirecto
        ? $"{nombre} REF {cobro.Referencia}"
        : $"{nombre} TERM {cobro.Referencia}";

    var registrado = false;

    // La terminal ya cobró pero falta registrarlo: la marca sigue (también en
    // disco, por si se apaga el equipo) hasta que el pago quede guardado.
    CobroIncierto? enDuda = null;

    if (cobro.EsDirecto)
    {
        enDuda = CobrosInciertosDeLaVenta().FirstOrDefault(c => c.Id == cobro.IdCobroIncierto)
            ?? CobrosInciertosDeLaVenta().FirstOrDefault(c =>
                c.Importe == cobro.Importe && c.Terminal != CobroIncierto.MercadoPago)
            ?? MarcarCobroTarjetaIncierto(cobro.Importe);

        enDuda.Referencia = cobro.Referencia;
        CobrosInciertosLocal.Guardar(enDuda);
    }

    var detalle = cobro.EsDirecto ? cobro.Detalle : null;

    if (detalle is not null && !string.IsNullOrWhiteSpace(detalle.Ultimos4))
        referencia += $" TARJ ****{detalle.Ultimos4}";

    var lineaTicket = AgregarPagoTarjetaTicket(
        null,
        cobro.Autorizacion,
        detalle?.Ultimos4,
        cobro.Importe,
        cobro.IdFormaPago == FormasPagoPos.TarjetaDebito,
        nombre,
        detalle,
        cobro.NombreCliente);

    bool ok;
    _cobroQueSeRegistra = enDuda;

    try
    {
        ok = await RegistrarPagoTarjetaAsync(
            cobro.IdFormaPago,
            cobro.Importe,
            referencia,
            $"{referencia} (SIN CONEXION)",
            cobro.Autorizacion,
            detalle: detalle,
            nombreCliente: cobro.NombreCliente,
            alRegistrar: () =>
            {
                registrado = true;

                // El cobro aprobado ya quedó aplicado: no se reanuda otra vez.
                if (cobro.EsDirecto)
                    NovaCoreESDM.Services.TerminalPago.TerminalPagoClient
                        .MarcarRegistrada(cobro.Referencia);

                if (enDuda is not null)
                    QuitarCobroTarjetaIncierto(enDuda);
            });
    }
    finally
    {
        _cobroQueSeRegistra = null;
    }

    // En cobro directo la terminal YA cobró: el mensaje lo deja claro para
    // que no se cobre de nuevo (al reintentar se reanuda ese mismo cobro).
    if (!ok && !registrado && cobro.EsDirecto && !string.IsNullOrWhiteSpace(MensajeError))
        MensajeError = $"La terminal cobró (ref. {cobro.Referencia}) pero no se pudo registrar el pago: {MensajeError}";

    if (!registrado)
        QuitarPagoTarjetaTicket(lineaTicket);

    return ok;
}


private async Task<bool> RegistrarPagoTarjetaAsync(
    int idFormaPago,
    decimal importe,
    string referencia,
    string referenciaSinConexion,
    string autorizacion,
    Action? alRegistrar,
    int? idTpvBancaria = null,
    DetalleTarjetaPago? detalle = null,
    string? nombreCliente = null)
{
    if (idTpvBancaria is <= 0)
        idTpvBancaria = null;

    nombreCliente = NormalizarNombreCliente(nombreCliente);

    if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
    {
        return await RegistrarPagoTarjetaLocalAsync(
            idFormaPago,
            importe,
            autorizacion,
            referenciaSinConexion,
            alRegistrar,
            idTpvBancaria,
            detalle,
            nombreCliente);
    }


    if (PagoSinConfirmar)
    {
        MensajeError =
            "El último pago no se pudo confirmar. Vuelve a presionar Cobrar para verificar la venta antes de cobrar otra vez.";

        return false;
    }


    if (IdVentaActual <= 0)
    {
        MensajeError =
            "No existe una venta activa.";

        return false;
    }


    if (importe <= 0)
    {
        MensajeError =
            "El importe del pago no es válido.";

        return false;
    }


    if (EstaProcesandoVenta)
        return false;


    EstaProcesandoVenta =
        true;

    MensajeError =
        string.Empty;


    try
    {
        var resultado =
            await _ventasService
                .RegistrarPagoAsync(
                    IdVentaActual,
                    new RegistrarPagoRequest
                    {
                        IdFormaPago =
                            idFormaPago,

                        IdBanco =
                            null,

                        IdTpvBancaria =
                            idTpvBancaria,

                        Importe =
                            importe,

                        Referencia =
                            referencia,

                        Autorizacion =
                            (autorizacion ?? string.Empty).Trim(),

                        DetalleTarjeta =
                            detalle,

                        NombreCliente =
                            nombreCliente
                    });


        // La misma autorización ya se registró hoy en esta terminal: puede
        // ser el mismo voucher capturado dos veces. El cajero decide.
        if (resultado.Res != 1 &&
            string.Equals(resultado.Code, "AUTORIZACION_DUPLICADA", StringComparison.OrdinalIgnoreCase))
        {
            var confirmar = ConfirmarAutorizacionDuplicadaAsync is not null &&
                            await ConfirmarAutorizacionDuplicadaAsync(
                                string.IsNullOrWhiteSpace(resultado.Msg)
                                    ? "Esa autorización ya se registró hoy en esta terminal."
                                    : resultado.Msg);

            if (!confirmar)
            {
                MensajeError =
                    "No se registró el pago: la autorización ya existe hoy en esa terminal. Revisa el voucher.";

                return false;
            }

            resultado =
                await _ventasService
                    .RegistrarPagoAsync(
                        IdVentaActual,
                        new RegistrarPagoRequest
                        {
                            IdFormaPago = idFormaPago,
                            IdBanco = null,
                            IdTpvBancaria = idTpvBancaria,
                            Importe = importe,
                            Referencia = referencia,
                            Autorizacion = (autorizacion ?? string.Empty).Trim(),
                            ConfirmarAutorizacionDuplicada = true,
                            DetalleTarjeta = detalle,
                            NombreCliente = nombreCliente
                        });
        }


        if (
            resultado.Res != 1 ||
            resultado.Data is null
        )
        {
            if (!ConexionService.EstaEnLinea)
            {
                // No se sabe si el servidor alcanzó a registrar el pago.
                PagoSinConfirmar =
                    true;

                MensajeError =
                    "Se fue el internet al registrar el pago con tarjeta y no se pudo confirmar. No lo vuelvas a capturar: cuando regrese la conexión la venta se recupera sola.";

                return false;
            }

            // Sin respuesta confirmada: se verifica antes de volver a cobrar.
            PagoSinConfirmar =
                true;

            MensajeError =
                string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible registrar el pago con tarjeta."
                    : resultado.Msg;

            return false;
        }


        PagoSinConfirmar =
            false;

        alRegistrar?.Invoke();

        MontoPagadoActual =
            resultado.Data.MontoPagado;

        SaldoActual =
            resultado.Data.Saldo;


        // Pago completo: se termina la venta (si falla, el pago ya quedó
        // y la venta se recupera; no se vuelve a cobrar).
        if (resultado.Data.PagoCompleto || resultado.Data.Saldo <= 0)
            return await FinalizarVentaAsync();


        return true;
    }
    catch (Exception ex)
    {
        PagoSinConfirmar =
            true;

        MensajeError =
            $"No fue posible registrar el pago con tarjeta: {ex.Message}";

        return false;
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
}




// =========================================================
// FINALIZAR VENTA A CRÉDITO
// =========================================================

/// <summary>Saldo del cliente antes de la nota a crédito (para el ticket).</summary>
private decimal? _saldoAnteriorCredito;

public async Task<bool> FinalizarVentaCreditoAsync()
{
    // =====================================================
    // VALIDAR VENTA
    // =====================================================

    // Sin internet (o venta que ya se hace en la caja): crédito con la
    // copia local; se registra en cartera al sincronizar.
    if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        return await FinalizarVentaCreditoLocalAsync();


    if (IdVentaActual <= 0)
    {
        MensajeError =
            "No existe una venta activa.";

        return false;
    }
    


    // =====================================================
    // VALIDAR CLIENTE
    // =====================================================

    if (ClientePosSeleccionado is null)
    {
        MensajeError =
            "Selecciona un cliente para realizar la venta a crédito.";

        return false;
    }


    if (EstaProcesandoVenta)
        return false;


    EstaProcesandoVenta =
        true;

    MensajeError =
        string.Empty;


    try
    {
        // =================================================
        // 1. MARCAR LA VENTA COMO CRÉDITO
        // =================================================

        var request =
            new ActualizarVentaRequest
            {
                IdCliente =
                    ClientePosSeleccionado.Id,

                TipoCliente =
                    "FRECUENTE",

                TipoVenta =
                    "CREDITO"
            };


        var resultadoActualizar =
            await _ventasService
                .ActualizarVentaAsync(
                    IdVentaActual,
                    request
                );


        if (resultadoActualizar.Res != 1)
        {
            MensajeError =
                string.IsNullOrWhiteSpace(
                    resultadoActualizar.Msg)
                    ? "No fue posible preparar la venta a crédito."
                    : resultadoActualizar.Msg;

            return false;
        }


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "VENTA MARCADA COMO CRÉDITO");

        Console.WriteLine(
            $"ID Venta: {IdVentaActual}");

        Console.WriteLine(
            $"Cliente: {ClientePosSeleccionado.Nombre}");

        Console.WriteLine(
            $"Total: ${Total:N2}");

        Console.WriteLine(
            "====================================");


        // Saldo antes de esta nota, para el comprobante de crédito
        // (si no responde, el ticket sale sin saldos).
        _saldoAnteriorCredito = null;
        try
        {
            var estado = await _creditoService.ConsultarEstadoAsync(ClientePosSeleccionado.Id, Total);
            if (estado.Res == 1 && estado.Data is not null)
                _saldoAnteriorCredito = estado.Data.SaldoDeudor;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"No se pudo leer el saldo para el ticket de crédito: {ex.Message}");
        }

        // =================================================
        // 2. FINALIZAR
        // =================================================
        //
        // Aquí entra nuestro finalizar.php actualizado.
        //
        // El backend:
        //
        // - vuelve a validar el crédito;
        // - descuenta inventario;
        // - genera ticket;
        // - finaliza la venta;
        // - genera REMISIÓN PPD;
        // - genera movimiento CARGO.
        //
        // Y FinalizarVentaAsync después procesa
        // impresión / WhatsApp / ticket.
        // =================================================

        var finalizada =
            await FinalizarVentaAsync();


        if (!finalizada)
        {
            /*
             * NO regresamos automáticamente a CONTADO.
             *
             * Esto es intencional.
             *
             * Si hubo un problema de red justo después
             * del COMMIT, no queremos hacer otro cambio
             * sin conocer el estado real del servidor.
             *
             * La venta se puede recuperar posteriormente.
             */

            return false;
        }


        return true;
    }
    catch (Exception ex)
    {
        MensajeError =
            $"No fue posible realizar la venta a crédito: {ex.Message}";

        return false;
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
}



// =========================================================
// ESTABLECER PRECIO MANUAL
// =========================================================

public async Task<bool> EstablecerPrecioManualAsync(
    DetalleVenta detalle,
    string tipoPrecio,
    decimal? precioPersonalizado = null,
    bool crearPrecioUnidad = false,
    bool? predeterminado = null
    )
{
    if (detalle is null)
        return false;

    if (BloquearSinConexion("poner un precio especial"))
        return false;


    if (IdVentaActual <= 0 ||
        detalle.IdDetalle <= 0)
    {
        MensajeError =
            "No existe una venta válida para modificar el precio.";

        return false;
    }

    if (string.IsNullOrWhiteSpace(tipoPrecio))
    {
        MensajeError =
            "Debe seleccionar un tipo de precio.";

        return false;
    }

    if (detalle.EstaSincronizando)
        return false;


    MensajeError =
        string.Empty;

    detalle.EstaSincronizando =
        true;

    detalle.TieneErrorSincronizacion =
        false;


    try
    {
        var resultado =
            await _ventasService
                .EstablecerPrecioManualAsync(
                    IdVentaActual,
                    detalle.IdDetalle,
                    tipoPrecio,
                    precioPersonalizado,
                    crearPrecioUnidad,
                    predeterminado);


        if (resultado.Res != 1)
        {
            detalle.TieneErrorSincronizacion =
                true;

            MensajeError =
                string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible cambiar el precio."
                    : resultado.Msg;

            return false;
        }


        AplicarActualizacionDetalle(
            detalle,
            resultado);


        MensajeError =
            string.Empty;

        return true;
    }
    catch (Exception ex)
    {
        detalle.TieneErrorSincronizacion =
            true;

        MensajeError =
            $"No fue posible cambiar el precio: {ex.Message}";

        return false;
    }
    finally
    {
        detalle.EstaSincronizando =
            false;
    }
}

// =========================================================
// ESTABLECER PRECIO AUTOMÁTICO
// =========================================================

public async Task<bool> EstablecerPrecioAutomaticoAsync(
    DetalleVenta detalle)
{
    if (detalle is null)
        return false;

    if (BloquearSinConexion("cambiar el tipo de precio"))
        return false;


    if (IdVentaActual <= 0 ||
        detalle.IdDetalle <= 0)
    {
        MensajeError =
            "No existe una venta válida para modificar el precio.";

        return false;
    }

    if (detalle.EstaSincronizando)
        return false;


    MensajeError =
        string.Empty;

    detalle.EstaSincronizando =
        true;

    detalle.TieneErrorSincronizacion =
        false;


    try
    {
        var resultado =
            await _ventasService
                .EstablecerPrecioAutomaticoAsync(
                    IdVentaActual,
                    detalle.IdDetalle);


        if (resultado.Res != 1)
        {
            detalle.TieneErrorSincronizacion =
                true;

            MensajeError =
                string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "No fue posible regresar al precio automático."
                    : resultado.Msg;

            return false;
        }


        AplicarActualizacionDetalle(
            detalle,
            resultado);


        MensajeError =
            string.Empty;

        return true;
    }
    catch (Exception ex)
    {
        detalle.TieneErrorSincronizacion =
            true;

        MensajeError =
            $"No fue posible regresar al precio automático: {ex.Message}";

        return false;
    }
    finally
    {
        detalle.EstaSincronizando =
            false;
    }
}


// =========================================================
// FINALIZAR VENTA
// =========================================================

public async Task<bool> FinalizarVentaAsync()
{
    if (EsVentaSinConexion)
    {
        // Ya estaba cobrada completa cuando se fue la luz: solo falta terminarla.
        if (EsVentaPagadaSinTerminar)
            return await TerminarVentaLocalAsync();

        MensajeError =
            "La venta sin conexión se termina al cobrarla en efectivo.";

        return false;
    }


    if (IdVentaActual <= 0)
    {
        MensajeError =
            "No existe una venta activa para finalizar.";

        return false;
    }


    try
    {
        var idVentaFinalizar =
            IdVentaActual;


        // =====================================================
        // GUARDAR SNAPSHOT DEL CARRITO
        // =====================================================

        /*
         * Guardamos los productos antes de finalizar
         * porque después limpiaremos el carrito.
         */

        var productosTicket =
            Carrito
                .Select(
                    detalle =>
                        new TicketVentaDetalle
                        {
                            Producto =
                                detalle.Producto.Nombre,

                            // CHG-0005: la pieza de promoción se identifica en el ticket.
                            Presentacion =
                                !detalle.EsPromocion
                                    ? detalle.TextoPresentacion
                                    : !string.IsNullOrWhiteSpace(detalle.PromocionNombre)
                                        ? $"{detalle.Producto.NombrePresentacion} - PROMO {detalle.PromocionNombre}"
                                        : detalle.PrecioUnitario <= 0m
                                            ? $"{detalle.Producto.NombrePresentacion} - PROMOCION (GRATIS)"
                                            : $"{detalle.Producto.NombrePresentacion} - PROMOCION",

                            Cantidad =
                                detalle.Cantidad,

                            UnidadMedida =
                                detalle.UnidadMedida,

                            PrecioUnitario =
                                detalle.PrecioUnitario,

                            Importe =
                                detalle.Importe,

                            Ubicacion =
                                UbicacionDe(detalle.Producto.Id)
                        })
                .ToList();


        var subtotalTicket =
            Subtotal;


        // =====================================================
        // FINALIZAR VENTA EN BACKEND
        // =====================================================

        var resultado =
            await _ventasService
                .FinalizarVentaAsync(
                    idVentaFinalizar
                );


        if (
            resultado.Res != 1 ||
            resultado.Data is null
        )
        {
            MensajeError =
                MensajeNoSeTermino(
                    string.IsNullOrWhiteSpace(
                        resultado.Msg
                    )
                        ? "No fue posible finalizar la venta."
                        : resultado.Msg);

            return false;
        }


        // =====================================================
        // IMPORTANTE:
        // A PARTIR DE AQUÍ LA VENTA YA ESTÁ FINALIZADA
        // =====================================================

        // La venta se cerró pagada: ya no queda ningún pago en duda.
        PagoSinConfirmar =
            false;

        QuitarCobrosInciertosDeLaVenta();

        /*
         * Ya existe en la BD.
         * Ya tiene folio de ticket.
         * Ya se descontó inventario.
         *
         * Lo que ocurra con impresión/WhatsApp
         * NO debe volver a finalizar la venta.
         */


        // =====================================================
        // GUARDAR DATOS DE LA VENTA FINALIZADA
        // =====================================================

        UltimoFolioTicket =
            resultado.Data.FolioTicket;

        // La caja recuerda su consecutivo para seguirlo si se va el internet.
        ConsecutivoTicketLocal.Aprender(
            resultado.Data.IdCaja > 0
                ? resultado.Data.IdCaja
                : PosSession.IdCaja,
            resultado.Data.CodigoUnidadOperativa,
            resultado.Data.SerieTicket,
            resultado.Data.NumeroTicket);


        VentaFinalizadaCorrectamente =
            true;


        // =====================================================
        // CONSTRUIR TICKET
        // =====================================================

        // Origen que se imprime bajo el logo: bodega(s) de donde salen los
        // productos; si no se conocen, el nombre de la unidad operativa.
        var nombreUnidadTicket =
            !string.IsNullOrWhiteSpace(resultado.Data.NombreBodegas)
                ? resultado.Data.NombreBodegas
                : await _terminalConfigurationService
                    .ObtenerOrigenTicketAsync();

        if (string.IsNullOrWhiteSpace(nombreUnidadTicket))
            nombreUnidadTicket = resultado.Data.NombreUnidadOperativa;

        var ticket =
            new TicketVenta
            {
                Empresa =
                    "GRUPO LUISFER",

                Sistema =
                    "ESDM",

                // Nombre de la unidad operativa (ej. "Tierra Colorada");
                // si no se conoce, el código que devolvió el servidor.
                UnidadOperativa =
                    !string.IsNullOrWhiteSpace(nombreUnidadTicket)
                        ? nombreUnidadTicket
                        : resultado.Data.CodigoUnidadOperativa,

                FolioTicket =
                    resultado.Data.FolioTicket,

                Uuid =
                    !string.IsNullOrWhiteSpace(resultado.Data.Uuid)
                        ? resultado.Data.Uuid
                        : UuidVentaActual,

                Fecha =
                    DateTime.Now,

                Caja =
                    resultado.Data.CodigoCaja,

                Cajero =
                    PosSession.NombreUsuario,

                Productos =
                    productosTicket,

                ProductosCancelados =
                    ProductosCanceladosParaTicket(),

                Subtotal =
                    subtotalTicket,

                Total =
                    resultado.Data.Total,

                // IVA / IEPS incluidos (el ticket solo los imprime si vienen > 0).
                Iva =
                    resultado.Data.TotalIva,

                Ieps =
                    resultado.Data.TotalIeps,

                Efectivo =
                    resultado.Data.Efectivo,

                Tarjeta =
                    resultado.Data.Tarjetas,

                PagosTarjeta =
                    PagosTarjetaParaTicket(),

                Transferencia =
                    resultado.Data.Transferencias,

                FormaPago =
                    ((resultado.Data.Efectivo > 0 ? 1 : 0) +
                     (resultado.Data.Tarjetas > 0 ? 1 : 0) +
                     (resultado.Data.Transferencias > 0 ? 1 : 0) +
                     (PagadoConSaldoDeEstaVenta(resultado.Data.SaldoCliente) > 0 ? 1 : 0)) > 1
                        ? "PAGO MIXTO"
                        : resultado.Data.Efectivo > 0
                            ? "Efectivo"
                            : resultado.Data.Tarjetas > 0
                                ? "Tarjeta"
                                : resultado.Data.Transferencias > 0
                                    ? (EsTodoDeposito(resultado.Data.Transferencias, resultado.Data.Depositos) ? "Depósito" : "Transferencia")
                                    : PagadoConSaldoDeEstaVenta(resultado.Data.SaldoCliente) > 0
                                        ? "Saldo del cliente"
                                        : (resultado.Data.Total > 0 && resultado.Data.MontoPagado == 0 ? "Crédito" : string.Empty),

                ContenidoQr =
                    TicketVenta.UrlPlataforma
            };

        // Efectivo: cuánto entregó el cliente y su cambio (solo de esta venta).
        if (ticket.Efectivo > 0m &&
            _idVentaEfectivoTicket == IdVentaActual &&
            _efectivoRecibidoTicket > 0m)
        {
            ticket.Recibido = _efectivoRecibidoTicket;
            ticket.Cambio = _cambioTicket;
        }

        _idVentaEfectivoTicket = 0;
        _efectivoRecibidoTicket = 0m;
        _cambioTicket = 0m;

        PasarSaldoAlTicket(ticket, resultado.Data.SaldoCliente);

        if (ticket.Transferencia > 0m &&
            _idVentaCuentasTransferencia == IdVentaActual)
        {
            ticket.CuentasTransferencia = _cuentasTransferenciaTicket.Distinct().ToList();
            ticket.ClientesTransferencia = _clientesTransferenciaTicket
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // Depósito: lo que diga el servidor; si no lo manda, lo registrado aquí.
        if (ticket.Transferencia > 0m)
        {
            var deposito = resultado.Data.Depositos > 0m
                ? resultado.Data.Depositos
                : (_idVentaCuentasTransferencia == IdVentaActual ? _depositoTicket : 0m);
            ticket.Deposito = Math.Min(deposito, ticket.Transferencia);
        }

        _idVentaCuentasTransferencia = 0;
        _cuentasTransferenciaTicket.Clear();
        _clientesTransferenciaTicket.Clear();
        _depositoTicket = 0m;

        // Pie dinámico: quién capturó (ticket enviado con F6) y saldos del crédito.
        if (EnvioActual is { } envioTicket && _idVentaEnvio == IdVentaActual)
            ticket.Capturista = envioTicket.Vendedor ?? string.Empty;

        // «Cliente:» en el ticket: el de mostrador que dejó sus datos en el
        // envío (alias); si no, el cliente elegido que no sea el genérico.
        ticket.ClienteTicket = NombreClienteVenta();

        if (ticket.EsCredito)
        {
            ticket.CreditoCliente = ClientePosSeleccionado?.Nombre ?? string.Empty;
            ticket.CreditoSaldoAnterior = _saldoAnteriorCredito;
        }

        _saldoAnteriorCredito = null;


        // =====================================================
        // LOG DE VENTA FINALIZADA
        // =====================================================

        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "VENTA FINALIZADA:");

        Console.WriteLine(
            $"ID Venta: {resultado.Data.IdVenta}");

        Console.WriteLine(
            $"Folio interno: {resultado.Data.Folio}");

        Console.WriteLine(
            $"Ticket: {resultado.Data.FolioTicket}");

        Console.WriteLine(
            $"Subtotal: {subtotalTicket}");

        Console.WriteLine(
            $"Total: {resultado.Data.Total}");

        Console.WriteLine(
            $"Efectivo: {resultado.Data.Efectivo}");

        Console.WriteLine(
            $"Tarjetas: {resultado.Data.Tarjetas}");

        Console.WriteLine(
            $"Transferencias: {resultado.Data.Transferencias}");

        Console.WriteLine(
            $"Productos ticket: {ticket.Productos.Count}");

        Console.WriteLine(
            "====================================");


        // Venta con factura (pedido de mayoreo [FACTURA] o marcada así):
        // se timbra antes de imprimir para que el ticket lleve el UUID.
        await FacturarSiAplicaAsync(
            resultado.Data.IdVenta,
            resultado.Data.RequiereFactura || EnvioActual?.RequiereFactura == true,
            ticket);

        await EntregarTicketYLimpiarAsync(
            ticket);

        return true;
    }
    catch (Exception ex)
    {
        MensajeError =
            MensajeNoSeTermino(
                $"No fue posible finalizar la venta: {ex.Message}");

        return false;
    }
}


/// <summary>
/// Si la venta ya tiene dinero registrado y no se pudo terminar, se dice que
/// NO se vuelva a cobrar y cómo reintentar, junto con la razón del servidor.
/// </summary>
private string MensajeNoSeTermino(string razon) =>
    MontoPagadoActual > 0 && SaldoPendiente <= 0
        ? $"El pago de ${MontoPagadoActual:N2} ya quedó registrado: NO lo vuelvas a cobrar. " +
          $"La venta no se pudo terminar: {razon} Corrige eso y presiona COBRAR (F10) para terminarla."
        : razon;


/// <summary>
/// Venta ya pagada que no se pudo terminar (el servidor la rechazó al
/// finalizar): COBRAR vuelve a intentar terminarla en lugar de no hacer nada.
/// </summary>
public bool EsVentaPagadaSinTerminar =>
    HayVentaActiva &&
    !VentaFinalizadaCorrectamente &&
    MontoPagadoActual > 0 &&
    SaldoPendiente <= 0;





// =========================================================
// ENTREGAR TICKET Y LIMPIAR LA VENTA (con o sin conexión)
// =========================================================

private async Task EntregarTicketYLimpiarAsync(
    TicketVenta ticket)
{
    // Efectivo que entregó el cliente y su cambio: la ventana de «Venta
    // finalizada» los muestra en grande para que el cajero dé el cambio.
    RecibidoVentaFinalizada = ticket.Recibido > 0m ? ticket.Recibido : 0m;
    CambioVentaFinalizada = ticket.Cambio > 0m ? ticket.Cambio : 0m;

    try
    {
        // =====================================================
        // SOLICITAR FORMA DE ENTREGA DEL TICKET
        // =====================================================

        string? opcionEntrega =
            null;


        if (SolicitarEntregaTicket is not null)
        {
            try
            {
                opcionEntrega =
                    await SolicitarEntregaTicket(
                        ticket
                    );
            }
            catch (Exception ex)
            {
                /*
                 * La venta YA terminó.
                 *
                 * Si la ventana tiene un problema,
                 * no debemos marcar la venta como fallida.
                 */

                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "VENTA FINALIZADA, PERO NO FUE POSIBLE MOSTRAR LA ENTREGA DEL TICKET:");

                Console.WriteLine(
                    ex.Message);

                Console.WriteLine(
                    "====================================");
            }
        }


        // =====================================================
        // PROCESAR OPCIÓN
        // =====================================================

        switch (opcionEntrega)
        {
            // =================================================
            // IMPRIMIR
            // =================================================

            case "IMPRIMIR":

                // =================================================
                // COPIAS SEGÚN LA FORMA DE PAGO
                // =================================================
                //
                // Efectivo o tarjeta 3, transferencia o crédito 5
                // (pago mixto: la que pida más). Van en un solo
                // trabajo de impresión, cada una con su corte.
                // =================================================
                try
                {
                    var copias =
                        TicketVentaService.CopiasSegunFormaPago(ticket);

                    var impreso =
                        await _ticketVentaService
                            .ImprimirCopiasAsync(
                                ticket,
                                copias
                            );

                    Console.WriteLine(
                        impreso
                            ? $"TICKET {ticket.FolioTicket}: {copias} COPIAS ENVIADAS A LA IMPRESORA"
                            : $"No se pudo confirmar la impresión del ticket {ticket.FolioTicket} ({copias} copias).");
                }
                catch (Exception exImpresion)
                {
                    Console.WriteLine(
                        "====================================");
                    Console.WriteLine(
                        $"VENTA FINALIZADA, PERO FALLÓ LA IMPRESIÓN DEL TICKET: {exImpresion.Message}");
                    Console.WriteLine(
                        "====================================");
                }

                break;


            // =================================================
            // WHATSAPP
            // =================================================

            case "WHATSAPP":

                try
                {
                    string? telefono =
                        null;


                    if (SolicitarTelefonoWhatsApp is not null)
                    {
                        telefono =
                            await SolicitarTelefonoWhatsApp();
                    }


                    if (string.IsNullOrWhiteSpace(telefono))
                    {
                        Console.WriteLine(
                            $"Ticket {ticket.FolioTicket}: envío por WhatsApp cancelado."
                        );

                        break;
                    }


                    var abierto =
                        await _whatsAppService
                            .AbrirWhatsAppAsync(
                                ticket,
                                telefono
                            );


                    if (abierto)
                    {
                        Console.WriteLine(
                            "====================================");

                        Console.WriteLine(
                            "WHATSAPP ABIERTO:");

                        Console.WriteLine(
                            $"Ticket: {ticket.FolioTicket}");

                        Console.WriteLine(
                            $"Teléfono: {telefono}");

                        Console.WriteLine(
                            "====================================");
                    }
                    else
                    {
                        Console.WriteLine(
                            $"No fue posible abrir WhatsApp para el ticket {ticket.FolioTicket}."
                        );

                        // Antes el cajero no veía ningún aviso.
                        _avisoDespuesDeVenta =
                            $"La venta {ticket.FolioTicket} quedó registrada, pero no se pudo abrir WhatsApp. Instala WhatsApp o revisa que el equipo tenga un navegador (Edge o Chrome).";
                    }
                }
                catch (Exception exWhatsApp)
                {
                    Console.WriteLine(
                        "====================================");

                    Console.WriteLine(
                        "VENTA FINALIZADA, PERO FALLÓ WHATSAPP:");

                    Console.WriteLine(
                        exWhatsApp.Message);

                    Console.WriteLine(
                        "====================================");
                }

                break;


            // =================================================
            // SIN TICKET
            // =================================================

            case "SIN_TICKET":

                Console.WriteLine(
                    $"Ticket {ticket.FolioTicket}: cliente no solicitó comprobante."
                );

                break;


            // =================================================
            // SIN OPCIÓN / VENTANA CERRADA
            // =================================================

            default:

                /*
                 * Incluso si el usuario cerró la ventana,
                 * la venta ya está finalizada.
                 */

                Console.WriteLine(
                    $"Ticket {ticket.FolioTicket}: no se seleccionó método de entrega."
                );

                break;
            
        }

        
        // Pedido enviado desde otra caja: orden de surtido sin precios.
        await ImprimirSurtidoSiAplicaAsync(ticket);


        // =====================================================
        // MOSTRAR CONFIRMACIÓN FINAL
        // =====================================================

        if (SolicitarConfirmacionVentaFinalizada is not null)
        {
            try
            {
                await SolicitarConfirmacionVentaFinalizada(
                    ticket.FolioTicket
                );
            }
            catch (Exception exConfirmacion)
            {
                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "VENTA FINALIZADA, PERO NO SE PUDO MOSTRAR LA CONFIRMACIÓN:");

                Console.WriteLine(
                    exConfirmacion.Message);

                Console.WriteLine(
                    "====================================");
            }
        }

        // =====================================================
        // LIMPIAR VENTA ACTUAL
        // =====================================================

        IdVentaActual =
            0;

        EnvioActual =
            null;

        UuidVentaActual =
            string.Empty;

        FolioVentaActual =
            string.Empty;

        MontoPagadoActual =
            0m;

        SaldoActual =
            0m;


        Carrito.Clear();


        ActualizarTotales();


        // Si algo de la entrega del ticket falló (p. ej. WhatsApp),
        // el aviso se muestra aquí en lugar de perderse.
        MensajeError =
            _avisoDespuesDeVenta ?? string.Empty;

        _avisoDespuesDeVenta =
            null;


    }
    catch (Exception ex)
    {
        MensajeError =
            $"La venta quedó registrada, pero falló la entrega del ticket: {ex.Message}";
    }
}


// =========================================================
// PROBAR ESTADO DE CRÉDITO
// =========================================================

public async Task<bool> ConsultarCreditoActualAsync()
{
    MensajeError =
        string.Empty;


    // =====================================================
    // VALIDAR CLIENTE
    // =====================================================

    if (ClientePosSeleccionado is null)
    {
        MensajeError =
            "Selecciona un cliente para realizar una venta a crédito.";

        return false;
    }


    // =====================================================
    // VALIDAR VENTA
    // =====================================================

    if (Carrito.Count == 0)
    {
        MensajeError =
            "Agrega productos antes de consultar el crédito.";

        return false;
    }


    if (Total <= 0)
    {
        MensajeError =
            "El total de la venta no es válido.";

        return false;
    }


    // =====================================================
    // CONSULTAR MOTOR CENTRAL
    // =====================================================

    var resultado =
        await _creditoService
            .ConsultarEstadoAsync(
                ClientePosSeleccionado.Id,
                Total
            );


    if (
        resultado.Res != 1 ||
        resultado.Data is null
    )
    {
        MensajeError =
            string.IsNullOrWhiteSpace(
                resultado.Msg)
                ? "No fue posible consultar el crédito del cliente."
                : resultado.Msg;

        return false;
    }


    // =====================================================
    // CRÉDITO NO AUTORIZADO
    // =====================================================

    if (!resultado.Data.PuedeVenderCredito)
    {
        var motivos =
            resultado.Data
                .MotivosBloqueo;


        MensajeError =
            motivos.Count > 0
                ? string.Join(
                    " ",
                    motivos
                )
                : "El cliente no tiene crédito disponible para esta venta.";

        return false;
    }


    // =====================================================
    // CRÉDITO AUTORIZADO
    // =====================================================

    Console.WriteLine(
        "====================================");

    Console.WriteLine(
        "CRÉDITO AUTORIZADO");

    Console.WriteLine(
        $"Cliente: {ClientePosSeleccionado.Nombre}");

    Console.WriteLine(
        $"Id cliente: {ClientePosSeleccionado.Id}");

    Console.WriteLine(
        $"Total venta: ${Total:N2}");

    Console.WriteLine(
        "====================================");


    MensajeError =
        string.Empty;


    return true;
}


public async Task<EstadoCreditoResponse?>
    ObtenerCreditoActualAsync()
{
    MensajeError =
        string.Empty;


    if (ClientePosSeleccionado is null)
    {
        MensajeError =
            "Selecciona un cliente para realizar una venta a crédito.";

        return null;
    }


    if (Carrito.Count == 0)
    {
        MensajeError =
            "Agrega productos antes de consultar el crédito.";

        return null;
    }


    if (Total <= 0)
    {
        MensajeError =
            "El total de la venta no es válido.";

        return null;
    }


    var resultado =
        await _creditoService
            .ConsultarEstadoAsync(
                ClientePosSeleccionado.Id,
                Total
            );


    if (
        resultado.Res != 1 ||
        resultado.Data is null
    )
    {
        MensajeError =
            string.IsNullOrWhiteSpace(resultado.Msg)
                ? "No fue posible consultar el crédito del cliente."
                : resultado.Msg;

        return null;
    }


    return resultado;
}



    // =========================================================
    // DISMINUIR CANTIDAD
    // =========================================================

    /*
     * También está pendiente sincronizar esto
     * con el backend.
     */
[RelayCommand]
private async Task DisminuirCantidadAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    // En 1 se quita la línea: EliminarProductoAsync pide su propio permiso.
    if (detalle.Cantidad <= 1 ||
        detalle.EstaSincronizando ||
        detalle.IdDetalle <= 0 ||
        !HayVentaActiva)
    {
        await DisminuirCantidadConPermisoAsync(
            detalle);

        return;
    }

    var cantidadAntes =
        detalle.Cantidad;

    // CHG-0002: bajar un producto anterior pide autorización.
    var permiso =
        await PedirPermisoQuitarAsync(
            detalle,
            cantidadAntes - 1);

    if (permiso is null)
        return;

    _quitarAutorizadoEnServidor =
        permiso.AutorizadoEnServidor;

    _quitarMotivo =
        permiso.Motivo;

    _quitarMotivoDetalle =
        permiso.MotivoDetalle;

    try
    {
        await DisminuirCantidadConPermisoAsync(
            detalle);

        if (Carrito.Contains(detalle) &&
            detalle.Cantidad < cantidadAntes)
        {
            RegistrarQuitado(
                detalle,
                cantidadAntes - detalle.Cantidad,
                permiso);
        }
    }
    finally
    {
        _quitarAutorizadoEnServidor =
            false;

        _quitarMotivo =
            null;

        _quitarMotivoDetalle =
            null;

        await CerrarPermisoAsync(
            permiso);
    }
}


private async Task DisminuirCantidadConPermisoAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    if (detalle.EstaSincronizando)
        return;

    if (detalle.IdDetalle <= 0 ||
        !HayVentaActiva)
    {
        MensajeError =
            "El producto todavía no está listo para modificar.";

        return;
    }


    MensajeError =
        string.Empty;


    // =========================================================
    // SI ESTÁ EN 1, USAMOS DELETE
    // =========================================================

    if (detalle.Cantidad <= 1)
    {
        await EliminarProductoAsync(
            detalle);

        return;
    }


    // =========================================================
    // SI ES MAYOR A 1, USAMOS PUT
    // =========================================================

    if (UsarVentaLocal())
    {
        CambiarCantidadLocal(
            detalle,
            detalle.Cantidad - 1);

        return;
    }

    var cantidadAnterior =
        detalle.Cantidad;

    var cantidadNueva =
        cantidadAnterior - 1;


    // UI optimista
    detalle.Cantidad =
        cantidadNueva;

    ActualizarTotales();

    detalle.EstaSincronizando =
        true;


    try
    {
        var resultado =
            await _ventasService
                .ActualizarCantidadProductoAsync(
                    IdVentaActual,
                    detalle.IdDetalle,
                    cantidadNueva,
                    _quitarAutorizadoEnServidor,
                    _quitarMotivo,
                    _quitarMotivoDetalle);


        if (resultado.Res == 1)
        {
            AplicarActualizacionDetalle(
                detalle,
                resultado);


            MensajeError =
                string.Empty;


            return;
        }


        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();

        MensajeError =
            string.IsNullOrWhiteSpace(resultado.Msg)
                ? "No fue posible disminuir la cantidad."
                : resultado.Msg;
    }
    catch (Exception ex)
    {
        detalle.Cantidad =
            cantidadAnterior;

        ActualizarTotales();

        MensajeError =
            $"No fue posible disminuir la cantidad: {ex.Message}";
    }
    finally
    {
        detalle.EstaSincronizando =
            false;
    }
}


    // =========================================================
    // ELIMINAR PRODUCTO
    // =========================================================

    /*
     *
     * DELETE
     * /api/pos/ventas/{id}/productos/{detalle}
     */
    
    
/// <summary>
/// Una venta con un pago ya registrado no se puede cancelar como carrito ni
/// quitarle productos (el servidor lo impide para no perder el dinero que ya
/// entró). Se le dice al cajero qué hacer, con los importes.
/// </summary>
private string MensajeVentaConPago() =>
    SaldoPendiente > 0
        ? $"Esta venta ya tiene ${MontoPagadoActual:N2} pagados. Cobra lo que falta (${SaldoPendiente:N2}) con COBRAR (F10) para terminarla. " +
          "Si el cliente ya no la quiere, termínala y cancélala desde Cancelaciones."
        : $"Esta venta ya está pagada (${MontoPagadoActual:N2}). Termínala con COBRAR (F10). " +
          "Si el cliente ya no la quiere, cancélala después desde Cancelaciones.";


[RelayCommand]
private async Task EliminarProductoAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;

    // Con un pago registrado el servidor no deja quitar productos: se avisa
    // antes de pedir la autorización del administrador.
    if (MontoPagadoActual > 0 && HayVentaActiva)
    {
        MensajeError = MensajeVentaConPago();
        return;
    }

    if (detalle.EstaSincronizando ||
        detalle.IdDetalle <= 0 ||
        !HayVentaActiva)
    {
        await EliminarProductoConPermisoAsync(
            detalle);

        return;
    }

    var cantidadAntes =
        detalle.Cantidad;

    // CHG-0002: quitar un producto que no es el último escaneado pide autorización.
    var permiso =
        await PedirPermisoQuitarAsync(
            detalle,
            0m);

    if (permiso is null)
        return;

    _quitarAutorizadoEnServidor =
        permiso.AutorizadoEnServidor;

    _quitarMotivo =
        permiso.Motivo;

    _quitarMotivoDetalle =
        permiso.MotivoDetalle;

    try
    {
        await EliminarProductoConPermisoAsync(
            detalle);

        if (!Carrito.Contains(detalle))
        {
            RegistrarQuitado(
                detalle,
                cantidadAntes,
                permiso);
        }
    }
    finally
    {
        _quitarAutorizadoEnServidor =
            false;

        _quitarMotivo =
            null;

        _quitarMotivoDetalle =
            null;

        await CerrarPermisoAsync(
            permiso);
    }
}


private async Task EliminarProductoConPermisoAsync(
    DetalleVenta? detalle)
{
    if (detalle is null)
        return;


    MensajeError =
        string.Empty;


    // =========================================================
    // NO ELIMINAR MIENTRAS SE ESTÁ SINCRONIZANDO
    // =========================================================

    if (detalle.EstaSincronizando)
    {
        MensajeError =
            "Espera un momento mientras se registra el producto.";

        return;
    }


    // =========================================================
    // VALIDAR DETALLE
    // =========================================================

    if (detalle.IdDetalle <= 0)
    {
        MensajeError =
            "El producto todavía no tiene un identificador válido.";

        return;
    }


    if (!HayVentaActiva)
    {
        MensajeError =
            "No existe una venta activa.";

        return;
    }


    if (UsarVentaLocal())
    {
        EliminarLineaLocal(
            detalle);

        return;
    }


    // =========================================================
    // GUARDAR DATOS ANTES DE MODIFICAR UI
    // =========================================================

    var idVenta =
        IdVentaActual;

    var idDetalle =
        detalle.IdDetalle;

    var indiceOriginal =
        Carrito.IndexOf(
            detalle);


    if (indiceOriginal < 0)
        return;


    // =========================================================
    // UI OPTIMISTA
    // =========================================================

    /*
     * El producto desaparece inmediatamente.
     *
     * El cajero NO espera la respuesta HTTP
     * para ver el cambio.
     */

    Carrito.Remove(
        detalle);

    ActualizarTotales();


    try
    {
        // =====================================================
        // SINCRONIZAR CON BACKEND
        // =====================================================

        var resultado =
            await _ventasService
                .EliminarProductoAsync(
                    idVenta,
                    idDetalle,
                    _quitarAutorizadoEnServidor,
                    _quitarMotivo,
                    _quitarMotivoDetalle);


        // =====================================================
        // BACKEND CONFIRMÓ
        // =====================================================

        if (resultado.Res == 1)
        {
            MensajeError =
                string.Empty;

            if (resultado.Data?.Inventario is { } inventarioQuitado)
                ActualizarExistenciaCatalogo(
                    detalle.Producto,
                    inventarioQuitado.ExistenciaDisponible);


            // =================================================
            // ¿ERA EL ÚLTIMO PRODUCTO?
            // =================================================

            /*
             * delete_detalle.php elimina también el encabezado
             * BORRADOR cuando ya no quedan detalles.
             */

            if (
                resultado.Data?.VentaEliminada ==
                true
            )
            {
                IdVentaActual =
                    0;

                UuidVentaActual =
                    string.Empty;

                FolioVentaActual =
                    string.Empty;


                /*
                 * Por seguridad.
                 *
                 * Si backend dice que la venta desapareció,
                 * el carrito local también debe estar vacío.
                 */
                Carrito.Clear();

                ActualizarTotales();
            }


            return;
        }


// =====================================================
// ¿REQUIERE CONCILIACIÓN CON MERCADO PAGO?
// =====================================================

if (
    resultado.RequiereConciliacionMp &&
    resultado.IdOperacionMp.HasValue &&
    resultado.IdOperacionMp.Value > 0
)
{
    var conciliacion =
        await ConciliarOperacionMercadoPagoAsync(
            resultado.IdOperacionMp.Value);


    // =================================================
    // TERMINÓ SIN PAGO
    // =================================================

    if (conciliacion.PuedeReintentarOperacion)
    {
        /*
         * estado_orden.php ya confirmó que la operación
         * terminó sin pago.
         *
         * Volvemos a ejecutar delete_detalle.php.
         *
         * El PHP nuevo podrá eliminar las operaciones MP
         * seguras y después eliminar el producto.
         */

        var segundoIntento =
            await _ventasService
                .EliminarProductoAsync(
                    idVenta,
                    idDetalle,
                    _quitarAutorizadoEnServidor,
                    _quitarMotivo,
                    _quitarMotivoDetalle);


        if (segundoIntento.Res == 1)
        {
            MensajeError =
                string.Empty;


            if (
                segundoIntento.Data?.VentaEliminada ==
                true
            )
            {
                IdVentaActual =
                    0;

                UuidVentaActual =
                    string.Empty;

                FolioVentaActual =
                    string.Empty;

                Carrito.Clear();

                ActualizarTotales();
            }


            return;
        }


        /*
         * Por seguridad NO hacemos un tercer intento
         * automáticamente.
         */

        RestaurarDetalleEnCarrito(
            detalle,
            indiceOriginal);


        MensajeError =
            string.IsNullOrWhiteSpace(
                segundoIntento.Msg)
                ? "No fue posible eliminar el producto después de conciliar Mercado Pago."
                : segundoIntento.Msg;


        return;
    }


    // =================================================
    // ACREDITADO O TODAVÍA INCIERTO
    // =================================================

    RestaurarDetalleEnCarrito(
        detalle,
        indiceOriginal);


    if (conciliacion.PagoRegistrado)
    {
        /*
         * Recuperamos la venta desde backend.
         *
         * Esto es especialmente importante si
         * estado_orden.php acaba de insertar el pago.
         */

        await CargarVentaActualAsync();
    }


    MensajeError =
        conciliacion.Mensaje;


    return;
}


// =====================================================
// BACKEND RECHAZÓ POR OTRO MOTIVO
// =====================================================

RestaurarDetalleEnCarrito(
    detalle,
    indiceOriginal);


MensajeError =
    string.IsNullOrWhiteSpace(
        resultado.Msg)
        ? "No fue posible eliminar el producto."
        : resultado.Msg;
    }
    catch (Exception ex)
    {
        // =====================================================
        // ERROR RED / SERVIDOR
        // =====================================================

        RestaurarDetalleEnCarrito(
            detalle,
            indiceOriginal);


        MensajeError =
            $"No fue posible eliminar el producto: {ex.Message}";
    }
}


    // =========================================================
    // CANCELAR VENTA
    // =========================================================

    /*
     * IMPORTANTE:
     *
     * Como ahora sí existe una venta real en PostgreSQL,
     * este método todavía NO está terminado.
     *
     * En el siguiente paso conectaremos:
     *
     * POST
     * /api/pos/ventas/{id}/cancelar
     *
     * Por ahora únicamente limpia el carrito visual.
     */
[RelayCommand]
private async Task CancelarVentaAsync()
{
    MensajeError =
        string.Empty;


    // =========================================================
    // SI NO HAY CARRITO, NO HACEMOS NADA
    // =========================================================

    if (
        Carrito.Count == 0 ||
        !HayVentaActiva
    )
    {
        return;
    }


    if (EstaProcesandoVenta)
        return;


    // Ya tiene un pago registrado en el servidor: no se puede borrar como
    // carrito. Se explica qué hacer (antes salía el texto técnico del servidor).
    if (!EsVentaSinConexion &&
        ConexionService.EstaEnLinea &&
        MontoPagadoActual > 0)
    {
        MensajeError = MensajeVentaConPago();
        return;
    }


    if (EsVentaSinConexion)
    {
        if (BloquearPorPagosLocales())
            return;

        DescartarVentaLocal();
        return;
    }


    if (!ConexionService.EstaEnLinea)
    {
        // Venta del servidor sin internet: se vacía la caja y el borrador
        // del servidor se cancela cuando regrese la conexión.
        if (MontoPagadoActual > 0)
        {
            MensajeError =
                "Esta venta ya tiene un pago registrado. Espera a que regrese el internet para cancelarla.";
            return;
        }

        VentasPendientesService.RegistrarBorradorAbandonado(
            IdVentaActual);

        DescartarVentaLocal();
        return;
    }


    // =========================================================
    // GUARDAR ESTADO ACTUAL
    // =========================================================

    var idVenta =
        IdVentaActual;


    var carritoAnterior =
        Carrito.ToList();


    var uuidAnterior =
        UuidVentaActual;


    var folioAnterior =
        FolioVentaActual;


    // =========================================================
    // UI OPTIMISTA
    // =========================================================

    /*
     * El cajero ve inmediatamente
     * el carrito vacío.
     */

    Carrito.Clear();

    IdVentaActual =
        0;

    UuidVentaActual =
        string.Empty;

    FolioVentaActual =
        string.Empty;


    ActualizarTotales();


    EstaProcesandoVenta =
        true;


    try
    {
        // =====================================================
        // BACKEND
        // =====================================================

        var resultado =
            await _ventasService
                .CancelarVentaAsync(
                    idVenta);


        // =====================================================
        // TODO CORRECTO
        // =====================================================

        if (
            resultado.Res == 1 &&
            resultado.Data?.VentaEliminada == true
        )
        {
            MensajeError =
                string.Empty;

            return;
        }
        
        
        // =====================================================
        // ¿REQUIERE CONCILIACIÓN CON MERCADO PAGO?
        // =====================================================

        if (
            resultado.RequiereConciliacionMp &&
            resultado.IdOperacionMp.HasValue &&
            resultado.IdOperacionMp.Value > 0
        )
        {
            var conciliacion =
                await ConciliarOperacionMercadoPagoAsync(
                    resultado.IdOperacionMp.Value);


            // =================================================
            // TERMINÓ SIN PAGO → REINTENTAR CANCELACIÓN
            // =================================================

            if (conciliacion.PuedeReintentarOperacion)
            {
                var segundoIntento =
                    await _ventasService
                        .CancelarVentaAsync(
                            idVenta);


                if (segundoIntento.Res == 1)
                {
                    /*
                     * La UI ya estaba limpia por tu operación
                     * optimista.
                     *
                     * Confirmamos que tampoco quede referencia
                     * a la venta anterior.
                     */

                    IdVentaActual =
                        0;

                    UuidVentaActual =
                        string.Empty;

                    FolioVentaActual =
                        string.Empty;

                    Carrito.Clear();

                    ActualizarTotales();

                    MensajeError =
                        string.Empty;


                    return;
                }


                // Segundo intento rechazado.
                RestaurarCarritoCancelado(
                    carritoAnterior,
                    idVenta,
                    uuidAnterior,
                    folioAnterior);


                MensajeError =
                    string.IsNullOrWhiteSpace(
                        segundoIntento.Msg)
                        ? "No fue posible cancelar el carrito después de conciliar Mercado Pago."
                        : segundoIntento.Msg;


                return;
            }


            // =================================================
            // ACREDITADO O ESTADO INCIERTO
            // =================================================

            RestaurarCarritoCancelado(
                carritoAnterior,
                idVenta,
                uuidAnterior,
                folioAnterior);


            if (conciliacion.PagoRegistrado)
            {
                await CargarVentaActualAsync();
            }


            MensajeError =
                conciliacion.Mensaje;


            return;
        }

        // =====================================================
        // BACKEND RECHAZÓ
        // =====================================================

        RestaurarCarritoCancelado(
            carritoAnterior,
            idVenta,
            uuidAnterior,
            folioAnterior);


        MensajeError =
            string.IsNullOrWhiteSpace(resultado.Msg)
                ? "No fue posible cancelar el carrito."
                : resultado.Msg;
    }
    catch (Exception ex)
    {
        // =====================================================
        // ERROR RED / SERVIDOR
        // =====================================================

        RestaurarCarritoCancelado(
            carritoAnterior,
            idVenta,
            uuidAnterior,
            folioAnterior);


        MensajeError =
            $"No fue posible cancelar el carrito: {ex.Message}";
    }
    finally
    {
        EstaProcesandoVenta =
            false;
    }
    
    
}



    // =========================================================
    // IMPRESIÓN DE TICKER
    // =========================================================

    [RelayCommand]
    private async Task ImprimirPruebaAsync()
    {
        MensajeError =
            string.Empty;

        try
        {
            var resultado =
                await _printerService
                    .ImprimirPruebaAsync();

            if (!resultado)
            {
                MensajeError =
                    "La impresora no confirmó la impresión de prueba.";
            }
        }
        catch (Exception ex)
        {
            MensajeError =
                $"No fue posible imprimir: {ex.Message}";
        }
    }
   
    
    // =========================================================
// PRUEBA DE CAJÓN
// =========================================================

    [RelayCommand]
    private async Task AbrirCajonPruebaAsync()
    {
        MensajeError =
            string.Empty;


        try
        {
            var resultado =
                await _printerService
                    .AbrirCajonAsync();


            if (!resultado)
            {
                MensajeError =
                    "La impresora no confirmó el comando de apertura del cajón.";

                return;
            }


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "COMANDO DE APERTURA DEL CAJÓN ENVIADO");

            Console.WriteLine(
                "====================================");
        }
        catch (Exception ex)
        {
            MensajeError =
                $"No fue posible abrir el cajón: {ex.Message}";
        }
    }
    
    
    // =========================================================
    // GENERAR FOLIO TEMPORAL
    // =========================================================

    private static string GenerarFolioTemporal()
    {
        /*
         * TEMPORAL.
         *
         * Luego utilizaremos la serie de ticket
         * y probablemente ultimo_folio de la caja.
         *
         * Ejemplo actual:
         *
         * POS-20260817123456789
         */

        return
            $"POS-{DateTime.Now:yyyyMMddHHmmssfff}";
    }


    // =========================================================
    // OBTENER INICIAL
    // =========================================================

    private static string ObtenerInicial(
        string nombre)
    {
        if (string.IsNullOrWhiteSpace(nombre))
            return "?";

        return nombre
            .Trim()
            .Substring(0, 1)
            .ToUpperInvariant();
    }
    
    
    // =========================================================
// CONCILIAR OPERACIÓN MERCADO PAGO
// =========================================================

private async Task<ResultadoConciliacionMercadoPago>
    ConciliarOperacionMercadoPagoAsync(
        long idOperacionMp)
{
    if (idOperacionMp <= 0)
    {
        return new ResultadoConciliacionMercadoPago
        {
            PuedeReintentarOperacion = false,
            PagoRegistrado = false,
            Mensaje =
                "La operación de Mercado Pago no es válida."
        };
    }


    try
    {
        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "CONCILIANDO OPERACIÓN MERCADO PAGO");

        Console.WriteLine(
            $"ID operación MP: {idOperacionMp}");

        Console.WriteLine(
            "====================================");


        var resultado =
            await _mercadoPagoService
                .ObtenerEstadoOrdenAsync(
                    idOperacionMp);


        // =====================================================
        // PAGO YA REGISTRADO EN NOVACORE
        // =====================================================

        if (
            resultado.Data?.PagoRegistrado == true
        )
        {
            return new ResultadoConciliacionMercadoPago
            {
                PuedeReintentarOperacion = false,
                PagoRegistrado = true,
                Mensaje =
                    "El pago con Mercado Pago fue acreditado. " +
                    "La venta ya no puede modificarse."
            };
        }


        // =====================================================
        // OPERACIÓN TERMINÓ SIN PAGO
        // =====================================================

        var status =
            resultado.Data?.Status?
                .Trim()
                .ToUpperInvariant()
            ?? string.Empty;


        if (
            status == "CANCELED" ||
            status == "CANCELLED" ||
            status == "EXPIRED" ||
            status == "FAILED" ||
            status == "REJECTED" ||
            status == "CANCELADO" ||
            status == "EXPIRADO" ||
            status == "RECHAZADO"
        )
        {
            return new ResultadoConciliacionMercadoPago
            {
                PuedeReintentarOperacion = true,
                PagoRegistrado = false,
                Mensaje =
                    "La operación de Mercado Pago terminó sin pago."
            };
        }


        // =====================================================
        // TODAVÍA NO SABEMOS CON CERTEZA EL RESULTADO
        // =====================================================

        return new ResultadoConciliacionMercadoPago
        {
            PuedeReintentarOperacion = false,
            PagoRegistrado = false,
            Mensaje =
                string.IsNullOrWhiteSpace(resultado.Msg)
                    ? "La operación de Mercado Pago todavía está pendiente. No se modificó la venta."
                    : resultado.Msg
        };
    }
    catch (Exception ex)
    {
        /*
         * MUY IMPORTANTE:
         *
         * Un error de red NO significa que el pago falló.
         *
         * Por eso nunca permitimos borrar/modificar
         * la venta solamente porque esta consulta falló.
         */

        return new ResultadoConciliacionMercadoPago
        {
            PuedeReintentarOperacion = false,
            PagoRegistrado = false,
            Mensaje =
                $"No fue posible confirmar el estado del pago con Mercado Pago: {ex.Message}"
        };
    }
}


    private sealed class ResultadoConciliacionMercadoPago
    {
        public bool PuedeReintentarOperacion { get; init; }

        public bool PagoRegistrado { get; init; }

        public string Mensaje { get; init; } =
            string.Empty;
    }
     
    // =========================================================
    // Quitar el producto del carrito
    // =========================================================
    
    
    private void RestaurarDetalleEnCarrito(
        DetalleVenta detalle,
        int indiceOriginal)
    {
        if (Carrito.Contains(detalle))
            return;


        if (
            indiceOriginal >= 0 &&
            indiceOriginal <= Carrito.Count
        )
        {
            Carrito.Insert(
                indiceOriginal,
                detalle);
        }
        else
        {
            Carrito.Add(
                detalle);
        }


        ActualizarTotales();
    }
   
    // =========================================================
    // Quitar todos los productos del carrito
    // =========================================================

    
    private void RestaurarCarritoCancelado(
        System.Collections.Generic.List<DetalleVenta> carritoAnterior,
        int idVentaAnterior,
        string uuidAnterior,
        string folioAnterior)
    {
        IdVentaActual =
            idVentaAnterior;

        UuidVentaActual =
            uuidAnterior;

        FolioVentaActual =
            folioAnterior;


        Carrito.Clear();


        foreach (var detalle in carritoAnterior)
        {
            Carrito.Add(
                detalle);
        }


        ActualizarTotales();
    }
    
    
    // =========================================================
// FILTRAR PRODUCTOS
// =========================================================

private void FiltrarProductos(
    string texto)
{
    texto =
        NormalizarTexto(
            texto
        );


    // =====================================================
    // SIN BÚSQUEDA → MOSTRAR TODO
    // =====================================================

    if (string.IsNullOrWhiteSpace(texto))
    {
        MostrarResultados(_productosCatalogoCompleto.ToList());
        return;
    }


    // =====================================================
    // BUSCAR Y CALCULAR RELEVANCIA
    // =====================================================

    var resultados =
        _productosCatalogoCompleto
            .Select(
                producto =>
                    new
                    {
                        Producto =
                            producto,

                        Puntaje =
                            CalcularPuntajeBusqueda(
                                producto,
                                texto
                            )
                    })
            .Where(
                x =>
                    x.Puntaje > 0
            )
            .OrderByDescending(
                x =>
                    x.Puntaje
            )
            .ThenBy(
                x =>
                    x.Producto
                        .NombreComercial
            )
            .Select(
                x =>
                    x.Producto
            )
            .ToList();


    // =====================================================
    // ACTUALIZAR RESULTADOS VISIBLES
    // =====================================================

    MostrarResultados(resultados);
}


// =========================================================
// CALCULAR RELEVANCIA DE BÚSQUEDA
// =========================================================

private static int CalcularPuntajeBusqueda(
    ProductoCatalogo producto,
    string busqueda)
{
    var nombre =
        NormalizarTexto(
            producto.NombreComercial
        );


    var codigo =
        NormalizarTexto(
            producto.Codigo
        );


    var sku =
        NormalizarTexto(
            producto.Sku
        );


    var codigoBarras =
        NormalizarTexto(
            producto.CodigoBarras
        );


    // =====================================================
    // COINCIDENCIA EXACTA
    // =====================================================

    if (nombre == busqueda)
        return 1000;


    // =====================================================
    // NOMBRE COMIENZA CON LO ESCRITO
    // =====================================================

    if (nombre.StartsWith(
            busqueda))
    {
        return 900;
    }


    // =====================================================
    // EL NOMBRE CONTIENE LO ESCRITO
    // =====================================================

    if (nombre.Contains(
            busqueda))
    {
        return 800;
    }


    // =====================================================
    // CÓDIGO / SKU / BARRAS
    // =====================================================

    if (
        codigo.Contains(busqueda) ||
        sku.Contains(busqueda) ||
        codigoBarras.Contains(busqueda)
    )
    {
        return 700;
    }


    // =====================================================
    // BUSCAR PALABRAS INDIVIDUALES
    // =====================================================

    var palabrasNombre =
        nombre.Split(
            ' ',
            StringSplitOptions
                .RemoveEmptyEntries
        );


    foreach (var palabra in palabrasNombre)
    {
        if (palabra.StartsWith(
                busqueda))
        {
            return 650;
        }


        var distancia =
            CalcularDistanciaLevenshtein(
                palabra,
                busqueda
            );


        /*
         * Permitimos:
         *
         * palabra corta -> 1 error
         * palabra más larga -> hasta 2 errores
         */

        var tolerancia =
            Math.Max(
                palabra.Length,
                busqueda.Length
            ) >= 7
                ? 2
                : 1;


        if (distancia <= tolerancia)
        {
            return
                500 - distancia;
        }
    }


    return 0;
}


// Los nombres del catálogo se normalizan una sola vez (antes se hacía 4 veces
// por producto en cada tecla).
private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string>
    _textoNormalizado = new();

private static string NormalizarTexto(
    string? texto)
{
    if (string.IsNullOrWhiteSpace(
            texto))
    {
        return string.Empty;
    }

    if (_textoNormalizado.TryGetValue(texto, out var guardado))
        return guardado;

    if (_textoNormalizado.Count > 50_000)
        _textoNormalizado.Clear();

    return _textoNormalizado[texto] = NormalizarTextoSinCache(texto);
}


private static string NormalizarTextoSinCache(
    string texto)
{


    var normalizado =
        texto
            .Trim()
            .ToLowerInvariant()
            .Normalize(
                System.Text
                    .NormalizationForm
                    .FormD
            );


    var caracteres =
        normalizado
            .Where(
                c =>
                    System.Globalization
                        .CharUnicodeInfo
                        .GetUnicodeCategory(c)
                    !=
                    System.Globalization
                        .UnicodeCategory
                        .NonSpacingMark
            )
            .ToArray();


    return new string(
            caracteres
        )
        .Normalize(
            System.Text
                .NormalizationForm
                .FormC
        );
}

private static int CalcularDistanciaLevenshtein(
    string origen,
    string destino)
{
    if (string.IsNullOrEmpty(origen))
        return destino.Length;


    if (string.IsNullOrEmpty(destino))
        return origen.Length;


    var matriz =
        new int[
            origen.Length + 1,
            destino.Length + 1
        ];


    for (
        var i = 0;
        i <= origen.Length;
        i++)
    {
        matriz[i, 0] =
            i;
    }


    for (
        var j = 0;
        j <= destino.Length;
        j++)
    {
        matriz[0, j] =
            j;
    }


    for (
        var i = 1;
        i <= origen.Length;
        i++)
    {
        for (
            var j = 1;
            j <= destino.Length;
            j++)
        {
            var costo =
                origen[i - 1] ==
                destino[j - 1]
                    ? 0
                    : 1;


            matriz[i, j] =
                Math.Min(
                    Math.Min(
                        matriz[i - 1, j] + 1,
                        matriz[i, j - 1] + 1
                    ),
                    matriz[i - 1, j - 1]
                    + costo
                );
        }
    }


    return matriz[
        origen.Length,
        destino.Length
    ];
}

private System.Threading.CancellationTokenSource? _esperaBusqueda;

// Se busca cuando se deja de teclear un momento (no en cada letra ni en
// cada dígito que manda el lector de códigos de barras).
partial void OnTextoBusquedaChanged(
    string value)
{
    NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar($"buscar «{value}»");
    _esperaBusqueda?.Cancel();

    if (string.IsNullOrWhiteSpace(value))
    {
        FiltrarProductos(value);
        return;
    }

    var espera = _esperaBusqueda = new System.Threading.CancellationTokenSource();
    _ = FiltrarDespuesDeTeclearAsync(value, espera.Token);
}


private async Task FiltrarDespuesDeTeclearAsync(string texto, System.Threading.CancellationToken cancelacion)
{
    try
    {
        await Task.Delay(150, cancelacion);
    }
    catch (TaskCanceledException)
    {
        return;
    }

    if (!cancelacion.IsCancellationRequested && texto == TextoBusqueda)
        FiltrarProductos(texto);
}



    // =========================================================
    // CAMBIO EN TEXTO DE BÚSQUEDA DE CLIENTE
    // =========================================================

    partial void OnTextoBusquedaClienteChanged(
        string value)
    {
        if (_ignorandoCambioBusquedaCliente)
            return;


        _ =
            BuscarClientesAsync(
                value
            );
    }
    
    // =========================================================
// BUSCAR CLIENTES
// =========================================================

    private async Task BuscarClientesAsync(
        string texto)
    {
        texto =
            texto?.Trim()
            ?? string.Empty;


        // Cada nueva escritura obtiene una versión distinta.
        var versionActual =
            ++_versionBusquedaCliente;


        // =====================================================
        // MENOS DE 2 CARACTERES
        // =====================================================

        if (texto.Length < 2)
        {
            ClientesEncontrados.Clear();

            MostrarSugerenciasClientes =
                false;

            return;
        }


        /*
         * Pequeño debounce.
         *
         * Si escribe:
         *
         * E
         * ES
         * EST
         * ESTE
         *
         * evitamos intentar actualizar visualmente
         * una respuesta vieja.
         */

        await Task.Delay(
            250
        );


        if (versionActual !=
            _versionBusquedaCliente)
        {
            return;
        }


        var resultado =
            await _clientesService
                .BuscarClientesAsync(
                    texto
                );


        /*
         * Mientras la API respondía pudo haber
         * cambiado nuevamente el texto.
         */

        if (versionActual !=
            _versionBusquedaCliente)
        {
            return;
        }


        ClientesEncontrados.Clear();


        if (resultado.Res != 1)
        {
            MostrarSugerenciasClientes =
                false;

            MensajeError =
                resultado.Msg
                ?? "No fue posible buscar clientes.";

            return;
        }


        foreach (var cliente in
                 resultado.Data)
        {
            ClientesEncontrados.Add(
                cliente
            );
        }


        MostrarSugerenciasClientes =
            ClientesEncontrados.Count > 0;
    }
    
// =========================================================
// SELECCIONAR CLIENTE
// =========================================================

[RelayCommand]
private async Task SeleccionarClienteAsync(
    ClientePos? cliente)
{
    if (cliente is null)
        return;


    MensajeError =
        string.Empty;


    // =====================================================
    // GUARDAR ESTADO ANTERIOR
    // =====================================================

    var clienteAnterior =
        ClientePosSeleccionado;

    var nombreAnterior =
        ClienteSeleccionado;


    // =====================================================
    // UI OPTIMISTA
    // =====================================================

    ClientePosSeleccionado =
        cliente;

    ClienteSeleccionado =
        cliente.Nombre;


    _ignorandoCambioBusquedaCliente =
        true;

    TextoBusquedaCliente =
        cliente.Nombre;

    _ignorandoCambioBusquedaCliente =
        false;


    ClientesEncontrados.Clear();

    MostrarSugerenciasClientes =
        false;


    // =====================================================
    // TODAVÍA NO EXISTE VENTA
    // =====================================================

    /*
     * No hacemos PUT.
     *
     * Cuando se agregue el primer producto,
     * create.php utilizará ClientePosSeleccionado.Id.
     */

    if (IdVentaActual <= 0)
        return;


    // =====================================================
    // LA VENTA YA EXISTE → ACTUALIZAR CLIENTE
    // =====================================================

    var request =
        new ActualizarVentaRequest
        {
            IdCliente =
                cliente.Id,

            TipoCliente =
                "FRECUENTE"
        };


    var resultado =
        await _ventasService
            .ActualizarVentaAsync(
                IdVentaActual,
                request
            );


    if (resultado.Res == 1)
        return;


    // =====================================================
    // BACKEND RECHAZÓ → RESTAURAR
    // =====================================================

    ClientePosSeleccionado =
        clienteAnterior;

    ClienteSeleccionado =
        nombreAnterior;


    _ignorandoCambioBusquedaCliente =
        true;

    TextoBusquedaCliente =
        clienteAnterior?.Nombre
        ?? string.Empty;

    _ignorandoCambioBusquedaCliente =
        false;


    MensajeError =
        string.IsNullOrWhiteSpace(
            resultado.Msg)
            ? "No fue posible asignar el cliente a la venta."
            : resultado.Msg;
}
    
// =========================================================
// VOLVER A CLIENTE MOSTRADOR
// =========================================================

/// <summary>
/// Venta ya finalizada: la siguiente empieza en cliente mostrador. Solo se
/// limpia en la caja; la venta cerrada no se toca (el servidor la rechaza
/// y antes regresaba el cliente anterior a la pantalla).
/// </summary>
public void ReiniciarClienteTrasVenta()
{
    ClientePosSeleccionado =
        null;

    ClienteSeleccionado =
        "Cliente mostrador";

    _ignorandoCambioBusquedaCliente =
        true;

    TextoBusquedaCliente =
        string.Empty;

    _ignorandoCambioBusquedaCliente =
        false;

    ClientesEncontrados.Clear();

    MostrarSugerenciasClientes =
        false;
}


[RelayCommand]
private async Task QuitarClienteAsync()
{
    MensajeError =
        string.Empty;


    // =====================================================
    // GUARDAR ESTADO ANTERIOR
    // =====================================================

    var clienteAnterior =
        ClientePosSeleccionado;

    var nombreAnterior =
        ClienteSeleccionado;


    // =====================================================
    // UI OPTIMISTA
    // =====================================================

    ClientePosSeleccionado =
        null;

    ClienteSeleccionado =
        "Cliente mostrador";


    _ignorandoCambioBusquedaCliente =
        true;

    TextoBusquedaCliente =
        string.Empty;

    _ignorandoCambioBusquedaCliente =
        false;


    ClientesEncontrados.Clear();

    MostrarSugerenciasClientes =
        false;


    // =====================================================
    // TODAVÍA NO EXISTE VENTA, O YA ERA MOSTRADOR
    // =====================================================

    if (IdVentaActual <= 0 || clienteAnterior is null)
        return;


    // =====================================================
    // VENTA EXISTENTE → QUITAR CLIENTE
    // =====================================================

    var request =
        new ActualizarVentaRequest
        {
            IdCliente =
                null,

            TipoCliente =
                "PUBLICO_GENERAL"
        };


    var resultado =
        await _ventasService
            .ActualizarVentaAsync(
                IdVentaActual,
                request
            );


    if (resultado.Res == 1)
        return;


    // =====================================================
    // BACKEND RECHAZÓ → RESTAURAR
    // =====================================================

    ClientePosSeleccionado =
        clienteAnterior;

    ClienteSeleccionado =
        nombreAnterior;


    _ignorandoCambioBusquedaCliente =
        true;

    TextoBusquedaCliente =
        clienteAnterior?.Nombre
        ?? string.Empty;

    _ignorandoCambioBusquedaCliente =
        false;


    MensajeError =
        string.IsNullOrWhiteSpace(
            resultado.Msg)
            ? "No fue posible cambiar la venta a cliente mostrador."
            : resultado.Msg;
}
    
    


    // =========================================================
    // ACTUALIZAR TOTALES
    // =========================================================

    private void ActualizarTotales()
    {
        // CHG-0005 fase 2: ¿la venta ya cumple alguna promoción?
        ProgramarRevisionPromociones();

        OnPropertyChanged(
            nameof(CarritoVacio));

        OnPropertyChanged(
            nameof(TieneProductos));

        OnPropertyChanged(
            nameof(CantidadProductos));

        OnPropertyChanged(
            nameof(Subtotal));

        OnPropertyChanged(
            nameof(Total));

        OnPropertyChanged(
            nameof(SaldoPendiente));

        OnPropertyChanged(
            nameof(TienePagosParciales));

        OnPropertyChanged(
            nameof(TextoCantidadProductos));
    }
}