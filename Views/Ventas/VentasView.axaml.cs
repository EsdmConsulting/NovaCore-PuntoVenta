using Avalonia;
using System;
using System.Threading.Tasks;

using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Avalonia.Interactivity;

using NovaCoreESDM.Models;
using NovaCoreESDM.Models.Productos;
using NovaCoreESDM.Models.Tickets;

using NovaCoreESDM.Services.Configuration;

using NovaCoreESDM.ViewModels.Ventas;
using Avalonia.VisualTree;

using NovaCoreESDM.Desktop.Services.MercadoPago;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Desktop.Views.MercadoPago;


namespace NovaCoreESDM.Views.Ventas;


public partial class VentasView : UserControl
{
    
    public ICommand EnfocarControlCommand { get; }
    
    private readonly TerminalConfigurationService
        _terminalConfigurationService;

    private readonly MercadoPagoService
        _mercadoPagoService;

    private VentasViewModel?
        _viewModel;


    private bool
        _productosCargados;
    
    private Window? _parentWindow;

    // =========================================================
    // CHECADORA / ESCÁNER DE CÓDIGO DE BARRAS (TECLADO HID)
    // =========================================================

    private readonly System.Text.StringBuilder _scannerBuffer = new();
    private DateTime _ultimoTiempoTeclaScanner = DateTime.MinValue;

    // Tiempo máximo entre letras para tomarlas como escáner. 100 ms deja
    // pasar a los inalámbricos/Bluetooth, que son algo más lentos.
    public const int ScannerMaxDelayMs = 100;

    // Letras que se retuvieron pensando que era el escáner. Si no llega el
    // Enter, era una persona tecleando rápido: se devuelven al campo.
    private readonly System.Text.StringBuilder _scannerRetenidas = new();
    private DispatcherTimer? _scannerTimer;
    private readonly System.Threading.SemaphoreSlim _semaforoEscaneo = new(1, 1);


    public VentasView()
    {
        // InitializeComponent carga el XAML y además llena los controles con
        // nombre (BuscadorProductosTextBox, BuscadorClienteTextBox…). Con solo
        // AvaloniaXamlLoader.Load quedaban en null y el cursor nunca llegaba
        // al buscador al entrar.
        InitializeComponent();
        

        _terminalConfigurationService =
            new TerminalConfigurationService();
        _mercadoPagoService =
            new MercadoPagoService();

        AttachedToVisualTree +=
            OnAttachedToVisualTree;
        DetachedFromVisualTree +=
            OnDetachedFromVisualTree;
    }

    

    // =========================================================
    // ADJUNTAR VISTA
    // =========================================================

    private async void OnAttachedToVisualTree(
        object? sender,
        Avalonia.VisualTreeAttachmentEventArgs e)
    {
        
        _parentWindow = TopLevel.GetTopLevel(this) as Window;
                if (_parentWindow != null)
                {
                    //_parentWindow.KeyDown += ParentWindow_KeyDown;
                    _parentWindow.AddHandler(InputElement.KeyDownEvent, ParentWindow_KeyDown, RoutingStrategies.Tunnel);
                }
        
        if (DataContext is not VentasViewModel viewModel)
            return;

        viewModel.RefrescarTecladoSan();
        
        
        // =========================================================
        // PREPARAR PANTALLA PARA NUEVA OPERACIÓN
        // =========================================================

        viewModel.TextoBusqueda =
            string.Empty;

        viewModel.TextoBusquedaCliente =
            string.Empty;

        viewModel.MensajeError =
            string.Empty;


        if (_viewModel != viewModel)
        {
            // =================================================
            // DESVINCULAR VIEWMODEL ANTERIOR
            // =================================================

            if (_viewModel is not null)
                DesvincularViewModel(_viewModel);


            // =================================================
            // GUARDAR VIEWMODEL
            // =================================================

            _viewModel =
                viewModel;


// =================================================
// VINCULAR EVENTOS
// =================================================

            _viewModel.SolicitarSeleccionPresentacion +=
                OnSolicitarSeleccionPresentacion;

            _viewModel.SolicitarCambioPresentacion +=
                OnSolicitarCambioPresentacion;

            _viewModel.SolicitarCambioContenido +=
                OnSolicitarCambioContenido;

            _viewModel.SolicitarVentaPorImporte +=
                OnSolicitarVentaPorImporte;

            _viewModel.CapturarPrecioSinCatalogo =
                CapturarPrecioSinCatalogoAsync;

            _viewModel.SolicitarCajaDestino =
                ElegirCajaDestinoAsync;

            _viewModel.SolicitarDatosPedido =
                PedirDatosPedidoAsync;

            _viewModel.SolicitarEditarCantidad +=
                OnSolicitarEditarCantidad;

            _viewModel.SolicitarCobro +=
                OnSolicitarCobro;

            _viewModel.SolicitarEntregaTicket +=
                OnSolicitarEntregaTicket;

            _viewModel.SolicitarFactura +=
                OnSolicitarFactura;

            _viewModel.SolicitarTelefonoWhatsApp +=
                OnSolicitarTelefonoWhatsApp;

            _viewModel.SolicitarConfirmacionVentaFinalizada +=
                OnSolicitarConfirmacionVentaFinalizada;

            _viewModel.SolicitarCambioPrecio +=
                OnSolicitarCambioPrecio;

            _viewModel.SolicitarPrecioAlAgregar +=
                OnSolicitarPrecioAlAgregar;

            _viewModel.SolicitarMisNotas +=
                OnSolicitarMisNotas;

            _viewModel.SolicitarAutorizacionQuitarProducto =
                MostrarAutorizacionQuitarProductoAsync;

            _viewModel.SolicitarMotivoQuitarProducto =
                MostrarMotivoQuitarProductoAsync;

            _viewModel.ConfirmarAutorizacionDuplicadaAsync =
                ConfirmarAutorizacionDuplicadaAsync;

            _viewModel.SolicitarPesoAlAgregar =
                PedirPesoAlAgregarAsync;

            _viewModel.SolicitarProductoGratis -=
                OnSolicitarProductoGratis;

            _viewModel.SolicitarProductoGratis +=
                OnSolicitarProductoGratis;

            _viewModel.SolicitarAplicarPromocion -=
                OnSolicitarAplicarPromocion;

            _viewModel.SolicitarAplicarPromocion +=
                OnSolicitarAplicarPromocion;

            _viewModel.PropertyChanged +=
                ViewModel_PropertyChanged;
        }


        if (_productosCargados)
        {
            EnfocarBuscadorProductos();

            return;
        }


        _productosCargados =
            true;


        // 1.3.6: la pantalla se vuelve a crear cada vez que se regresa a
        // «Nueva venta». El catálogo vive en el ViewModel: solo se vuelve a
        // descargar si tiene más de unos minutos (o con «Actualizar»).
        if (!viewModel.CatalogoReciente)
            await viewModel
                .CargarProductosAsync();


        await viewModel
            .CargarVentaActualAsync();
        // =====================================================
        // DEJAR ESCÁNER LISTO
        // =====================================================

        EnfocarBuscadorProductos();
    }


// =========================================================
// PROCESAMIENTO CENTRALIZADO DE CÓDIGO DE BARRAS / CHECADORA
// =========================================================

    private async Task ProcesarCodigoBarrasEscaneadoAsync(string codigo)
    {
        if (_viewModel is null || string.IsNullOrWhiteSpace(codigo))
            return;

        await _semaforoEscaneo.WaitAsync();
        try
        {
            // Limpiamos cualquier texto que haya podido entrar al buscador
            _viewModel.TextoBusqueda = string.Empty;
            if (BuscadorProductosTextBox != null)
            {
                BuscadorProductosTextBox.Text = string.Empty;
            }

            // Si el buscador de clientes tenía foco y le cayó el carácter inicial, lo restauramos
            if (BuscadorClienteTextBox != null && BuscadorClienteTextBox.IsFocused && !string.IsNullOrEmpty(BuscadorClienteTextBox.Text))
            {
                if (BuscadorClienteTextBox.Text.Length > 0 && BuscadorClienteTextBox.Text[^1] == codigo[0])
                {
                    BuscadorClienteTextBox.Text = BuscadorClienteTextBox.Text[..^1];
                }
            }

            // Consultar producto por código de barras y agregar automáticamente al carrito
            var encontrado = await _viewModel.ProcesarCodigoEscaneadoAsync(codigo);

            if (!encontrado)
            {
                // En caso de no ser encontrado: queda listo en el buscador para revisión o búsqueda manual
                _viewModel.TextoBusqueda = codigo;
                if (BuscadorProductosTextBox != null)
                {
                    BuscadorProductosTextBox.Text = codigo;
                    EnfocarBuscadorProductos();
                }
            }
            else
            {
                // Producto agregado con éxito al carrito
                EnfocarBuscadorProductos();
            }
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible procesar el código: {ex.Message}";
        }
        finally
        {
            _semaforoEscaneo.Release();
        }
    }

    // Si en un momento no llega el Enter del escáner, las letras retenidas
    // eran de una persona: se escriben en el campo donde estaba el cursor.
    private void ProgramarDevolucionLetras()
    {
        _scannerTimer ??= CrearTimerEscaner();
        _scannerTimer.Stop();
        _scannerTimer.Start();
    }

    private DispatcherTimer CrearTimerEscaner()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ScannerMaxDelayMs + 80) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            DevolverLetrasRetenidas();
            _scannerBuffer.Clear();
        };
        return timer;
    }

    private void DevolverLetrasRetenidas()
    {
        _scannerTimer?.Stop();

        if (_scannerRetenidas.Length == 0)
            return;

        var texto = _scannerRetenidas.ToString();
        _scannerRetenidas.Clear();

        if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox campo || campo.IsReadOnly)
            return;

        var actual = campo.Text ?? string.Empty;
        var inicio = Math.Min(campo.SelectionStart, campo.SelectionEnd);
        var fin = Math.Max(campo.SelectionStart, campo.SelectionEnd);
        inicio = Math.Clamp(inicio, 0, actual.Length);
        fin = Math.Clamp(fin, inicio, actual.Length);

        if (campo.MaxLength > 0)
            texto = texto[..Math.Max(0, Math.Min(texto.Length, campo.MaxLength - (actual.Length - (fin - inicio))))];

        if (texto.Length == 0)
            return;

        campo.Text = actual[..inicio] + texto + actual[fin..];
        campo.CaretIndex = inicio + texto.Length;
        campo.SelectionStart = campo.SelectionEnd = campo.CaretIndex;
    }


    private static char? ObtenerCaracterDeTecla(KeyEventArgs e)
    {
        // 1. Si Avalonia proporciona KeySymbol imprimible
        if (!string.IsNullOrEmpty(e.KeySymbol) && e.KeySymbol.Length == 1)
        {
            char c = e.KeySymbol[0];
            if (!char.IsControl(c) && c >= 32 && c <= 126)
                return c;
        }

        // 2. Mapeo por Key enum para compatibilidad universal con lectores USB HID
        if (e.Key >= Key.D0 && e.Key <= Key.D9)
            return (char)('0' + (e.Key - Key.D0));

        if (e.Key >= Key.NumPad0 && e.Key <= Key.NumPad9)
            return (char)('0' + (e.Key - Key.NumPad0));

        if (e.Key >= Key.A && e.Key <= Key.Z)
        {
            char c = (char)('A' + (e.Key - Key.A));
            return e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? c : char.ToLower(c);
        }

        if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
            return '-';

        return null;
    }

// =========================================================
// ESCÁNER / ENTER DESDE EL INPUT MANUAL
// =========================================================

    private async void BuscadorProductosTextBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Down || e.Key == Key.Right)
        {
            var listBox = this.FindControl<ListBox>("CatalogoProductosListBox");
            if (listBox != null && listBox.IsVisible && listBox.ItemCount > 0)
            {
                e.Handled = true;
                listBox.Focus();
                if (listBox.SelectedIndex < 0) listBox.SelectedIndex = 0;
            }
            return;
        }

        if (e.Key != Key.Enter)
            return;

        e.Handled = true;

        var codigo = BuscadorProductosTextBox?.Text?.Trim();
        if (string.IsNullOrWhiteSpace(codigo))
            return;

        await ProcesarCodigoBarrasEscaneadoAsync(codigo);
    }
    
    
    // =========================================================
    // CAMBIAR PRESENTACIÓN DE UN RENGLÓN
    // =========================================================

    // CAJA QUE SOLO VENDE: a qué caja de la sucursal se envía el ticket
    /// <summary>F7: referencia del cliente para el pedido por anticipado.</summary>
    private async Task<(string Referencia, string Telefono, string Nota)?> PedirDatosPedidoAsync(string referenciaSugerida)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window parentWindow)
            return null;

        var ventana = new PedidoAnticipadoWindow(
            referenciaSugerida,
            $"{_viewModel.Carrito.Count} renglón(es) · ${_viewModel.Total:N2}");

        var ok = await ventana.ShowDialog<bool>(parentWindow);

        return ok ? (ventana.Referencia, ventana.Telefono, ventana.Nota) : null;
    }


    private async Task<(NovaCoreESDM.Models.CobroTickets.CajaCobro Caja, NovaCoreESDM.Models.CobroTickets.DatosPedidoEnvio Datos)?> ElegirCajaDestinoAsync(
        System.Collections.Generic.IReadOnlyList<NovaCoreESDM.Models.CobroTickets.CajaCobro> cajas)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window parentWindow)
            return null;

        var ventana = new EnviarCobroWindow(
            cajas,
            _viewModel.Total,
            _viewModel.Carrito.Count,
            _viewModel.ClientePosSeleccionado);

        var aceptado = await ventana.ShowDialog<bool>(parentWindow);

        return aceptado && ventana.CajaElegida is not null
            ? (ventana.CajaElegida, ventana.Datos)
            : null;
    }


    // PRODUCTO SIN PRECIO EN LA TIENDA: el cajero escribe el precio
    private async Task<decimal?> CapturarPrecioSinCatalogoAsync(
        string producto,
        string presentacion,
        string? errorAnterior)
    {
        if (TopLevel.GetTopLevel(this) is not Window parentWindow)
            return null;

        var ventana = new CapturarPrecioWindow(
            producto,
            presentacion,
            errorAnterior,
            VentasViewModel.PrecioCapturadoMaximo);

        var aceptado = await ventana.ShowDialog<bool>(parentWindow);

        return aceptado ? ventana.PrecioCapturado : null;
    }


    // CUÁNTO CONTIENE EL RENGLÓN (Caja de 8 KG en vez de 10)
    private async void OnSolicitarCambioContenido(DetalleVenta detalle)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window parentWindow)
            return;

        try
        {
            var ventana = new CambiarContenidoWindow(
                detalle.Producto.Nombre,
                detalle.Producto.NombrePresentacion,
                detalle.Producto.FactorConversion,
                detalle.FactorCatalogo,
                detalle.UnidadBase,
                detalle.PrecioUnitario);

            var aceptado = await ventana.ShowDialog<bool>(parentWindow);

            if (aceptado)
                await _viewModel.CambiarContenidoRenglonAsync(detalle, ventana.ContenidoSeleccionado);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError = $"No fue posible cambiar el contenido: {ex.Message}";
        }
    }


    private async void OnSolicitarVentaPorImporte(DetalleVenta detalle)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window parentWindow)
            return;

        try
        {
            var ventana = new VenderPorImporteWindow(
                detalle.Producto.Nombre,
                detalle.Producto.NombrePresentacion,
                detalle.EsVentaPorPeso,
                detalle.UnidadMedida ?? string.Empty,
                detalle.PrecioUnitario,
                detalle.Cantidad,
                detalle.Producto.FactorConversion,
                detalle.UnidadBase);

            if (await ventana.ShowDialog<bool>(parentWindow))
                await _viewModel.AplicarVentaPorImporteAsync(detalle, ventana.Resultado);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError = $"No fue posible calcular por importe: {ex.Message}";
        }
    }


    private async void OnSolicitarCambioPresentacion(
        DetalleVenta detalle,
        ProductoCatalogo producto)
    {
        if (_viewModel is null)
            return;

        try
        {
            if (TopLevel.GetTopLevel(this) is not Window parentWindow)
                return;

            var configuracion =
                await _terminalConfigurationService
                    .ObtenerConfiguracionAsync();

            var selector =
                new SeleccionarPresentacionWindow(
                    producto,
                    configuracion?.UnidadCodigo ?? string.Empty,
                    detalle.Producto.IdPresentacion,
                    // Al cambiar se conserva el tipo del renglón (o MENUDEO).
                    string.IsNullOrWhiteSpace(detalle.TipoPrecioAplicado)
                        ? "MENUDEO"
                        : detalle.TipoPrecioAplicado);

            var resultado =
                await selector.ShowDialog<bool>(parentWindow);

            if (!resultado || selector.PresentacionSeleccionada is null)
                return;

            var nueva = selector.PresentacionSeleccionada;
            decimal? cantidadNueva = null;

            // Entre peso y pieza la cantidad no significa lo mismo: se pide
            // la nueva y va en el mismo PUT. Si se cancela, no se cambia nada.
            var eraPorPeso = VentasViewModel.EsUnidadPorPeso(
                string.IsNullOrWhiteSpace(detalle.UnidadMedida)
                    ? detalle.Producto.UnidadMedida
                    : detalle.UnidadMedida);
            var esPorPeso = VentasViewModel.EsUnidadPorPeso(nueva.UnidadMedida);

            if (esPorPeso && !eraPorPeso)
            {
                var pesoWindow = new CapturarPesoWindow(
                    producto.NombreComercial,
                    nueva.NombrePresentacion,
                    nueva.UnidadMedida,
                    nueva.Precio);

                if (!await pesoWindow.ShowDialog<bool>(parentWindow) ||
                    pesoWindow.PesoIngresado <= 0m)
                    return;

                cantidadNueva = pesoWindow.PesoIngresado;
            }
            else if (!esPorPeso && eraPorPeso)
            {
                var cantidadWindow = new EditarCantidadWindow(
                    1,
                    producto.NombreComercial,
                    nueva.NombrePresentacion,
                    nueva.Precio);

                if (!await cantidadWindow.ShowDialog<bool>(parentWindow) ||
                    cantidadWindow.CantidadSeleccionada <= 0)
                    return;

                cantidadNueva = cantidadWindow.CantidadSeleccionada;
            }

            await _viewModel.CambiarPresentacionRenglonAsync(
                detalle,
                nueva.IdPresentacion,
                cantidadNueva);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible cambiar la presentación: {ex.Message}";
        }
    }


    // =========================================================
    // SELECCIONAR PRESENTACIÓN
    // =========================================================

    private async void OnSolicitarSeleccionPresentacion(
        ProductoCatalogo producto)
    {
        if (_viewModel is null)
            return;

        try
        {
            var parentWindow =
                TopLevel.GetTopLevel(this)
                    as Window;

            if (parentWindow is null)
            {
                _viewModel.MensajeError =
                    "No fue posible abrir el selector de presentación.";

                return;
            }


            var configuracion =
                await _terminalConfigurationService
                    .ObtenerConfiguracionAsync();

            if (configuracion is null)
            {
                _viewModel.MensajeError =
                    "No existe una caja configurada para este equipo.";

                return;
            }


            var selector =
                new SeleccionarPresentacionWindow(
                    producto,
                    configuracion.UnidadCodigo
                );


            var resultado =
                await selector
                    .ShowDialog<bool>(
                        parentWindow
                    );


            if (!resultado)
                return;


            if (selector.PresentacionSeleccionada is null)
                return;


            // ================================================
            // VENTA POR PESO (KG / GRA)
            // ================================================
            var presentacionSel = selector.PresentacionSeleccionada;
            var esKg = presentacionSel.UnidadMedida.Equals("KG", StringComparison.OrdinalIgnoreCase)
                    || presentacionSel.UnidadMedida.Equals("GRA", StringComparison.OrdinalIgnoreCase)
                    || presentacionSel.UnidadMedida.Equals("GR", StringComparison.OrdinalIgnoreCase);

            if (esKg)
            {
                var pesoWindow = new CapturarPesoWindow(
                    producto.NombreComercial,
                    presentacionSel.NombrePresentacion,
                    presentacionSel.UnidadMedida,
                    presentacionSel.Precio);

                var confirmado = await pesoWindow.ShowDialog<bool>(parentWindow);

                if (!confirmado || pesoWindow.PesoIngresado <= 0m)
                    return;

                // Ajustar la cantidad comercial al peso real
                presentacionSel = new PresentacionVentaItem
                {
                    IdPresentacion    = selector.PresentacionSeleccionada.IdPresentacion,
                    NombrePresentacion= selector.PresentacionSeleccionada.NombrePresentacion,
                    UnidadMedida      = selector.PresentacionSeleccionada.UnidadMedida,
                    FactorConversion  = selector.PresentacionSeleccionada.FactorConversion,
                    CodigoBarras      = selector.PresentacionSeleccionada.CodigoBarras,
                    EsBase            = selector.PresentacionSeleccionada.EsBase,
                    Precio            = selector.PresentacionSeleccionada.Precio,
                    TienePrecio       = selector.PresentacionSeleccionada.TienePrecio,
                    CantidadPeso      = pesoWindow.PesoIngresado
                };
            }

            await _viewModel
                .AgregarPresentacionAlCarritoAsync(
                    producto,
                    presentacionSel
                );
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible seleccionar la presentación: {ex.Message}";
        }
    }


    // =========================================================
    // CHG-0005 FASE 2: APLICAR PROMOCIÓN CONFIGURADA
    // =========================================================
    //
    // Siempre con la autorización del supervisor (el administrador
    // que cobra no se la pide a sí mismo). El servidor vuelve a
    // revisar que se cumpla y ajusta las piezas.
    // =========================================================

    private async void OnSolicitarAplicarPromocion(
        NovaCoreESDM.Models.Ventas.PromocionVenta promocion)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow? autorizacion = null;

        try
        {
            if (!NovaCoreESDM.Models.Session.PosSession.EsAdministrador)
            {
                autorizacion =
                    new NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow(
                        "Autorizar promoción",
                        $"Promoción «{promocion.TextoTitulo}»: {promocion.Descripcion}. " +
                        $"El cliente ahorra ${promocion.Ahorro:N2}. Se necesita la autorización de un administrador.");

                if (await autorizacion.ShowDialog<string?>(owner) is null)
                {
                    _viewModel.MensajeError =
                        "No se autorizó: la promoción no se aplicó.";

                    return;
                }
            }

            await _viewModel.AplicarPromocionAutorizadaAsync(promocion);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible aplicar la promoción: {ex.Message}";
        }
        finally
        {
            if (autorizacion is not null)
            {
                try
                {
                    await new NovaCoreESDM.Services.Cancelaciones.CancelacionesService()
                        .CerrarAutorizacionAsync();
                }
                catch
                {
                    // El servidor la vence sola.
                }
            }

            EnfocarBuscadorProductos();
        }
    }


    // =========================================================
    // CHG-0005: PRODUCTO GRATIS POR PROMOCIÓN
    // =========================================================
    //
    // 1. Autorización del administrador (no se la pide a sí mismo).
    // 2. Cuántas piezas se regalan (1 si la línea tiene 1).
    // 3. El servidor separa esas piezas a $0.00 (PROMOCIÓN).
    // =========================================================

    private async void OnSolicitarProductoGratis(
        DetalleVenta detalle)
    {
        if (_viewModel is null ||
            !_viewModel.PuedeRegalarProducto(detalle))
            return;

        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;

        NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow? autorizacion = null;

        try
        {
            var autorizo =
                NovaCoreESDM.Models.Session.PosSession.NombreUsuario;

            if (!NovaCoreESDM.Models.Session.PosSession.EsAdministrador)
            {
                autorizacion =
                    new NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow(
                        "Autorizar producto gratis",
                        $"Promoción: piezas de «{detalle.Producto.Nombre}» (${detalle.PrecioUnitario:N2} c/u) " +
                        "pasarán a $0.00 y saldrán en el ticket como PROMOCIÓN. Se necesita la autorización de un administrador.");

                autorizo =
                    await autorizacion.ShowDialog<string?>(owner);

                if (autorizo is null)
                {
                    _viewModel.MensajeError =
                        "No se autorizó: el producto conserva su precio.";

                    return;
                }
            }


            // ¿Cuántas piezas? (por peso: cuántos kilos)
            var ventanaGratis =
                new ProductoGratisWindow(
                    detalle.Producto.Nombre,
                    detalle.Producto.NombrePresentacion,
                    detalle.Cantidad,
                    detalle.PrecioUnitario,
                    _viewModel.Total,
                    detalle.EsVentaPorPeso);

            if (!await ventanaGratis.ShowDialog<bool>(owner))
                return;

            var cantidad =
                ventanaGratis.CantidadSeleccionada;

            var precioNormal =
                detalle.PrecioUnitario;

            var nombre =
                detalle.Producto.Nombre;

            if (await _viewModel.RegistrarProductoGratisAsync(detalle, cantidad))
            {
                Console.WriteLine(
                    $"Producto gratis: {nombre} x{cantidad:0.###} (precio normal ${precioNormal:N2}), autorizó {autorizo}.");
            }
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible regalar el producto: {ex.Message}";
        }
        finally
        {
            // La autorización sirve para una sola promoción.
            if (autorizacion is not null)
            {
                try
                {
                    await new NovaCoreESDM.Services.Cancelaciones.CancelacionesService()
                        .CerrarAutorizacionAsync();
                }
                catch
                {
                    // El servidor la vence sola.
                }
            }

            EnfocarBuscadorProductos();
        }
    }


    // =========================================================
    // CHG-0002: AUTORIZAR QUITAR UN PRODUCTO ANTERIOR
    // =========================================================

    private async Task<VentasViewModel.AdministradorAutorizo?> MostrarAutorizacionQuitarProductoAsync(
        string titulo,
        string descripcion)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var ventana =
            new NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow(
                titulo,
                descripcion);

        var nombre =
            await ventana.ShowDialog<string?>(owner);

        EnfocarBuscadorProductos();

        if (nombre is null || ventana.Autorizado is null)
            return null;

        return new VentasViewModel.AdministradorAutorizo
        {
            IdUsuario = ventana.Autorizado.IdUsuario,
            Usuario = ventana.Autorizado.Usuario ?? string.Empty,
            Nombre = ventana.Autorizado.Nombre ?? nombre
        };
    }


    // SQL 233: por qué se quita un producto anterior (como en SAN).
    private async Task<VentasViewModel.MotivoQuitarProducto?> MostrarMotivoQuitarProductoAsync(
        string accion)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var ventana =
            new MotivoCancelacionWindow(accion);

        var aceptado =
            await ventana.ShowDialog<bool?>(owner);

        if (aceptado != true || string.IsNullOrWhiteSpace(ventana.Clave))
        {
            EnfocarBuscadorProductos();
            return null;
        }

        return new VentasViewModel.MotivoQuitarProducto
        {
            Clave = ventana.Clave,
            Detalle = ventana.Detalle
        };
    }


    private async void OnSolicitarCambioPrecio(
        DetalleVenta detalle)
    {
        if (_viewModel is null)
            return;

        // CHG-0004: se valida antes de pedir la contraseña al administrador.
        if (!_viewModel.PuedeCambiarPrecio(detalle))
            return;

        NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow? autorizacion = null;

        try
        {
            var parentWindow =
                TopLevel.GetTopLevel(this)
                    as Window;

            if (parentWindow is null)
            {
                _viewModel.MensajeError =
                    "No fue posible abrir el selector de precio.";

                return;
            }


            // =================================================
            // CHG-0004: AUTORIZACIÓN DEL ADMINISTRADOR
            // =================================================
            //
            // El cajero no cambia precios sin autorización. El
            // administrador que está cobrando no se la pide a sí
            // mismo. El servidor lo vuelve a validar y guarda el
            // precio anterior, el nuevo y quién autorizó.
            // =================================================

            var precioAnterior =
                detalle.PrecioUnitario;

            var autorizo =
                NovaCoreESDM.Models.Session.PosSession.NombreUsuario;

            if (!NovaCoreESDM.Models.Session.PosSession.EsAdministrador)
            {
                autorizacion =
                    new NovaCoreESDM.Views.Sesion.AutorizacionAdministradorWindow(
                        "Autorizar cambio de precio",
                        $"Para cambiar el precio de «{detalle.Producto.Nombre}» (hoy ${precioAnterior:N2}) " +
                        "se necesita la autorización de un administrador. La autorización es solo para este cambio.");

                autorizo =
                    await autorizacion
                        .ShowDialog<string?>(
                            parentWindow
                        );

                if (autorizo is null)
                {
                    _viewModel.MensajeError =
                        "No se autorizó: el precio no cambió.";

                    return;
                }
            }


            var window =
                new SeleccionarPrecioWindow(
                    detalle,
                    _viewModel.IdVentaActual
                );


            var resultado =
                await window
                    .ShowDialog<SeleccionPrecioResultado?>(
                        parentWindow
                    );


            if (resultado is null)
                return;


            if (
                string.IsNullOrWhiteSpace(
                    resultado.TipoPrecio
                )
            )
            {
                _viewModel.MensajeError =
                    "No se seleccionó un tipo de precio válido.";

                return;
            }


            var cambiado =
                await _viewModel
                    .EstablecerPrecioManualAsync(
                        detalle,
                        resultado.TipoPrecio,
                        resultado.PrecioPersonalizado,
                        resultado.CrearPrecioUnidad,
                        resultado.Predeterminado
                    );

            if (cambiado)
            {
                Console.WriteLine(
                    $"Precio de {detalle.Producto.Nombre} cambiado de ${precioAnterior:N2} a ${detalle.PrecioUnitario:N2} " +
                    $"({resultado.TipoPrecio}), autorizó {autorizo}.");
            }
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible cambiar el precio: {ex.Message}";
        }
        finally
        {
            // La autorización sirve para un solo cambio.
            if (autorizacion is not null)
            {
                try
                {
                    await new NovaCoreESDM.Services.Cancelaciones.CancelacionesService()
                        .CerrarAutorizacionAsync();
                }
                catch
                {
                    // El servidor la vence sola.
                }
            }

            EnfocarBuscadorProductos();
        }
    }


    // =========================================================
    // MIS NOTAS ENVIADAS: EDITAR UNA NOTA YA MANDADA A COBRAR
    // =========================================================

    private bool _abriendoMisNotas;

    private async void OnSolicitarMisNotas()
    {
        if (_viewModel is null ||
            _abriendoMisNotas ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        _abriendoMisNotas = true;

        try
        {
            var lista = new MisNotasEnviadasWindow();
            await lista.ShowDialog(owner);

            if (lista.NotaElegida is not { } nota)
                return;

            string? motivo = null;

            // Todavía está en la otra caja: se confirma porque su pase deja de servir.
            if (!nota.EsRegresada)
            {
                var confirmar = new NovaCoreESDM.Views.CobroTickets.RegresarNotaWindow(
                    $"Pase {nota.NumeroPase} · ${nota.Total:N2}",
                    "La nota sale de " +
                    (nota.CajaDestino is null ? "la lista de cobro" : nota.CajaDestino.Codigo) +
                    " y se abre aquí para editarla. El pase que trae el cliente deja de servir: " +
                    "al volver a enviarla con F6 se imprime uno nuevo.",
                    "Editar (Enter)");

                if (!await confirmar.ShowDialog<bool>(owner))
                    return;

                motivo = confirmar.Motivo;
            }

            await _viewModel.EditarNotaEnviadaAsync(nota, motivo);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible abrir la nota: {ex.Message}";
        }
        finally
        {
            _abriendoMisNotas = false;
            EnfocarBuscadorProductos();
        }
    }


    // =========================================================
    // PRECIO AL AGREGAR (solo los de la lista, sin contraseña)
    // =========================================================

    private bool _eligiendoPrecioAlAgregar;

    private async void OnSolicitarPrecioAlAgregar(
        DetalleVenta detalle)
    {
        if (_viewModel is null ||
            _eligiendoPrecioAlAgregar ||
            TopLevel.GetTopLevel(this) is not Window parentWindow)
            return;

        _eligiendoPrecioAlAgregar = true;

        try
        {
            var resultado =
                await new SeleccionarPrecioWindow(
                        detalle,
                        _viewModel.IdVentaActual,
                        soloLista: true)
                    .ShowDialog<SeleccionPrecioResultado?>(
                        parentWindow);

            // Esc / «Dejar este precio»: se queda con el que entró.
            if (resultado is null ||
                string.IsNullOrWhiteSpace(resultado.TipoPrecio) ||
                string.Equals(resultado.TipoPrecio, detalle.TipoPrecioAplicado, StringComparison.OrdinalIgnoreCase))
                return;

            // Ya no está en la venta (lo quitaron mientras elegía).
            if (!_viewModel.Carrito.Contains(detalle))
                return;

            await _viewModel.EstablecerPrecioManualAsync(
                detalle,
                resultado.TipoPrecio,
                null,
                false,
                null);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible cambiar el precio: {ex.Message}";
        }
        finally
        {
            _eligiendoPrecioAlAgregar = false;
            EnfocarBuscadorProductos();

            // Caja rápida: después del precio, las piezas o kg.
            if (_viewModel.TomarCantidadPendienteCajaRapida(detalle))
                OnSolicitarEditarCantidad(detalle);
        }
    }


    // =========================================================
    // EDITAR CANTIDAD
    // =========================================================

    private async void OnSolicitarEditarCantidad(
        DetalleVenta detalle)
    {
        try
        {
            await EditarCantidadAsync(detalle);
        }
        catch (Exception ex)
        {
            if (_viewModel is not null)
                _viewModel.MensajeError = $"No fue posible cambiar la cantidad: {ex.Message}";
        }

        // Caja rápida: listo para escanear el siguiente.
        if (_viewModel?.ModoCajaRapida == true)
            EnfocarBuscadorProductos();
    }


    private async Task EditarCantidadAsync(
        DetalleVenta detalle)
    {
        if (detalle is null)
            return;

        var owner =
            TopLevel.GetTopLevel(this)
                as Window;

        if (owner is null)
            return;


        // =========================================================
        // VENTA POR PESO
        // KG / GRA
        // =========================================================

        if (detalle.EsVentaPorPeso)
        {
            var ventanaPeso =
                new EditarPesoWindow(
                    detalle.Cantidad
                );

            var resultadoPeso =
                await ventanaPeso.ShowDialog<bool>(
                    owner
                );

            if (!resultadoPeso)
                return;

            await _viewModel
                .ActualizarCantidadManualAsync(
                    detalle,
                    ventanaPeso.PesoSeleccionado
                );

            return;
        }


        // =========================================================
        // VENTA POR UNIDADES
        // PZA / CAJ / PQ / BT / ETC.
        // =========================================================

        /*
         * EditarCantidadWindow sigue trabajando con int
         * porque esta ventana representa unidades completas.
         *
         * Llegados a este punto sabemos que NO es KG ni GRA.
         */
        var cantidadActual =
            decimal.ToInt32(
                detalle.Cantidad
            );

        var ventanaCantidad =
            new EditarCantidadWindow(
                cantidadActual,
                detalle.Producto.Nombre,
                detalle.Producto.NombrePresentacion,
                detalle.PrecioUnitario,
                detalle.MaximoLinea
            );

        var resultadoCantidad =
            await ventanaCantidad.ShowDialog<bool>(
                owner
            );

        if (!resultadoCantidad)
            return;

        await _viewModel
            .ActualizarCantidadManualAsync(
                detalle,
                ventanaCantidad.CantidadSeleccionada
            );
    }
    

    // =========================================================
    // COBRAR
    // =========================================================

    // =========================================================
    // COBRAR (el flujo vive en FlujoCobro; también lo usa «Cobro de tickets»)
    // =========================================================

    private FlujoCobro? _flujoCobro;

    private FlujoCobro? Flujo()
    {
        if (_viewModel is null)
            return null;

        return _flujoCobro ??= new FlujoCobro(
            _viewModel,
            () => TopLevel.GetTopLevel(this) as Window,
            () =>
            {
                if (this.FindControl<TextBox>("BuscadorClienteTextBox") is { } cliente)
                    cliente.Text = string.Empty;

                if (this.FindControl<TextBox>("BuscadorProductosTextBox") is { } productos)
                    productos.Text = string.Empty;
            },
            EnfocarBuscadorProductos);
    }

    private async void OnSolicitarCobro()
    {
        if (Flujo() is { } flujo)
            await flujo.CobrarAsync();
    }

    private Task<string?> OnSolicitarEntregaTicket(TicketVenta ticket) =>
        Flujo()?.EntregaTicketAsync(ticket) ?? Task.FromResult<string?>(null);

    private Task<NovaCoreESDM.Models.Facturacion.ResultadoFactura?> OnSolicitarFactura(int idVenta, string folio, decimal total) =>
        Flujo()?.FacturaAsync(idVenta, folio, total) ?? Task.FromResult<NovaCoreESDM.Models.Facturacion.ResultadoFactura?>(null);

    private Task<string?> OnSolicitarTelefonoWhatsApp() =>
        Flujo()?.TelefonoWhatsAppAsync() ?? Task.FromResult<string?>(null);

    private Task OnSolicitarConfirmacionVentaFinalizada(string folioTicket) =>
        Flujo()?.ConfirmacionVentaFinalizadaAsync(folioTicket) ?? Task.CompletedTask;


// =========================================================
// ENFOCAR BUSCADOR / ESCÁNER
// =========================================================

    private void EnfocarBuscadorProductos()
    {
        Dispatcher.UIThread.Post(
            () =>
            {
                if (BuscadorProductosTextBox is null)
                    return;

                if (!BuscadorProductosTextBox.IsAttachedToVisualTree())
                    return;

                BuscadorProductosTextBox.Focus();

                BuscadorProductosTextBox.SelectAll();
            },
            DispatcherPriority.Background
        );
    }


    // =========================================================
    // DESVINCULAR EVENTOS
    // =========================================================

    private void OnDetachedFromVisualTree(
        object? sender,
        Avalonia.VisualTreeAttachmentEventArgs e)
    {
        
        if (_parentWindow != null)
        {
            //_parentWindow.KeyDown -= ParentWindow_KeyDown;
            _parentWindow.RemoveHandler(InputElement.KeyDownEvent, ParentWindow_KeyDown);
            _parentWindow = null;
        }
        
        if (_viewModel is not null)
            DesvincularViewModel(_viewModel);


        _viewModel =
            null;
    }


    /// <summary>
    /// Suelta TODOS los avisos del ViewModel. Antes faltaban algunos y cada
    /// pantalla vieja de «Nueva venta» se quedaba en memoria (y seguía
    /// recibiendo avisos) mientras el punto de venta estuviera abierto.
    /// </summary>
    private void DesvincularViewModel(VentasViewModel vm)
    {
        vm.SolicitarSeleccionPresentacion -= OnSolicitarSeleccionPresentacion;
        vm.SolicitarCambioPresentacion -= OnSolicitarCambioPresentacion;
        vm.SolicitarCambioContenido -= OnSolicitarCambioContenido;
        vm.SolicitarVentaPorImporte -= OnSolicitarVentaPorImporte;
        vm.SolicitarEditarCantidad -= OnSolicitarEditarCantidad;
        vm.SolicitarCobro -= OnSolicitarCobro;
        vm.SolicitarEntregaTicket -= OnSolicitarEntregaTicket;
        vm.SolicitarFactura -= OnSolicitarFactura;
        vm.SolicitarTelefonoWhatsApp -= OnSolicitarTelefonoWhatsApp;
        vm.SolicitarConfirmacionVentaFinalizada -= OnSolicitarConfirmacionVentaFinalizada;
        vm.SolicitarCambioPrecio -= OnSolicitarCambioPrecio;
        vm.SolicitarPrecioAlAgregar -= OnSolicitarPrecioAlAgregar;
        vm.SolicitarMisNotas -= OnSolicitarMisNotas;
        vm.SolicitarProductoGratis -= OnSolicitarProductoGratis;
        vm.SolicitarAplicarPromocion -= OnSolicitarAplicarPromocion;
        vm.PropertyChanged -= ViewModel_PropertyChanged;

        // Las funciones solo se sueltan si todavía son de esta pantalla.
        if (vm.CapturarPrecioSinCatalogo == CapturarPrecioSinCatalogoAsync) vm.CapturarPrecioSinCatalogo = null;
        if (vm.SolicitarCajaDestino == ElegirCajaDestinoAsync) vm.SolicitarCajaDestino = null;
        if (vm.SolicitarDatosPedido == PedirDatosPedidoAsync) vm.SolicitarDatosPedido = null;
        if (vm.SolicitarAutorizacionQuitarProducto == MostrarAutorizacionQuitarProductoAsync) vm.SolicitarAutorizacionQuitarProducto = null;
        if (vm.SolicitarMotivoQuitarProducto == MostrarMotivoQuitarProductoAsync) vm.SolicitarMotivoQuitarProducto = null;
        if (vm.ConfirmarAutorizacionDuplicadaAsync == ConfirmarAutorizacionDuplicadaAsync) vm.ConfirmarAutorizacionDuplicadaAsync = null;
        if (vm.SolicitarPesoAlAgregar == PedirPesoAlAgregarAsync) vm.SolicitarPesoAlAgregar = null;
    }


    // =========================================================
    // CATÁLOGO POR PÁGINAS
    // =========================================================

    // Al llegar cerca del final del scroll se agregan más tarjetas.
    private void CatalogoScrollViewer_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer scroll || _viewModel is null || !_viewModel.HayMasProductos)
            return;

        if (scroll.Offset.Y + scroll.Viewport.Height >= scroll.Extent.Height - 600)
            _viewModel.CargarMasProductos();
    }


    // Resultados nuevos (búsqueda o recarga): se regresa al inicio de la lista.
    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Teclado SAN: el renglón activo siempre a la vista.
        // Caja rápida: elegido el cliente, a seguir escaneando.
        if (e.PropertyName == nameof(VentasViewModel.ClientePosSeleccionado))
        {
            if (_viewModel?.ModoCajaRapida == true && _viewModel.ClientePosSeleccionado is not null)
                EnfocarBuscadorProductos();
            return;
        }

        if (e.PropertyName == nameof(VentasViewModel.ClienteVisibleCajaRapida))
        {
            if (_viewModel?.ClienteVisibleCajaRapida == true)
                EnfocarClienteCajaRapida();
            return;
        }

        if (e.PropertyName == nameof(VentasViewModel.ModoCajaRapida))
        {
            CajaRapida_CambioModo();
            return;
        }

        if (e.PropertyName == nameof(VentasViewModel.RenglonActivo))
        {
            if (_viewModel?.RenglonActivo is { } activo && _viewModel.EsTecladoSan)
                Dispatcher.UIThread.Post(
                    () => this.FindControl<ItemsControl>("CarritoItemsControl")?.ContainerFromItem(activo)?.BringIntoView(),
                    DispatcherPriority.Background);
            return;
        }

        if (e.PropertyName != nameof(VentasViewModel.Productos))
            return;

        CajaRapida_ResultadosCambiaron();

        var scroll = this.FindControl<ScrollViewer>("CatalogoScrollViewer");

        if (scroll is not null)
            scroll.Offset = new Avalonia.Vector(scroll.Offset.X, 0);
    }
    
   private void ParentWindow_KeyDown(object? sender, KeyEventArgs e)
{
    var ahora = DateTime.UtcNow;
    var diff = (ahora - _ultimoTiempoTeclaScanner).TotalMilliseconds;

    // =================================================
    // DETECCIÓN DE CHECADORA / PISTOLA DE CÓDIGO DE BARRAS
    // =================================================

    // 1. Detectar ENTER (fin de lectura de la checadora)
    if (e.Key == Key.Enter || e.Key == Key.Return)
    {
        if (_scannerBuffer.Length >= 3 && diff <= ScannerMaxDelayMs + 30)
        {
            e.Handled = true;
            var codigoEscaneado = _scannerBuffer.ToString().Trim();
            _scannerBuffer.Clear();
            _scannerRetenidas.Clear();
            _scannerTimer?.Stop();

            _ = ProcesarCodigoBarrasEscaneadoAsync(codigoEscaneado);
            return;
        }

        DevolverLetrasRetenidas();
        _scannerBuffer.Clear();
    }
    else
    {
        var caracter = ObtenerCaracterDeTecla(e);
        if (caracter.HasValue)
        {
            if (diff > ScannerMaxDelayMs)
            {
                DevolverLetrasRetenidas();
                _scannerBuffer.Clear();
            }

            _scannerBuffer.Append(caracter.Value);
            _ultimoTiempoTeclaScanner = ahora;

            // Si ya van 2 o más teclas en ráfaga rápida (< 70ms),
            // corresponde indiscutiblemente a la checadora.
            // Consumimos el evento para evitar que contamine controles con foco.
            if (_scannerBuffer.Length >= 2 && diff <= ScannerMaxDelayMs)
            {
                e.Handled = true;
                _scannerRetenidas.Append(caracter.Value);
                ProgramarDevolucionLetras();
                return;
            }
        }
        else
        {
            // Teclas de control (flechas, escape, etc.) que no sean modificadores
            if (e.Key != Key.LeftShift && e.Key != Key.RightShift &&
                e.Key != Key.LeftCtrl && e.Key != Key.RightCtrl &&
                e.Key != Key.LeftAlt && e.Key != Key.RightAlt)
            {
                DevolverLetrasRetenidas();
                _scannerBuffer.Clear();
            }
        }
    }


    // =================================================
    // TECLADO ESTILO SAN (por equipo, en Configuración)
    // Sustituye la cadena F5–F12 de abajo. F8 y F10 los
    // atiende MainWindow (bandeja y menú de caja).
    // =================================================
    // =================================================
    // SHIFT+F6 - MIS NOTAS ENVIADAS (en los dos teclados)
    // =================================================
    if (e.Key == Key.F6 && e.KeyModifiers == KeyModifiers.Shift)
    {
        e.Handled = true;
        if (DataContext is VentasViewModel vmNotas)
            vmNotas.AbrirMisNotasCommand.Execute(null);
        return;
    }

    // =================================================
    // SHIFT+F1 - VISTA SIMPLE / VISTA COMPLETA (por equipo)
    // =================================================
    if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.Shift)
    {
        e.Handled = true;
        if (DataContext is VentasViewModel vmVista && !vmVista.ModoCajaRapida)
            vmVista.CambiarVistaMostradorCommand.Execute(null);
        return;
    }

    // =================================================
    // VISTA MOSTRADOR: F1 tabla/catálogo, ↑↓ renglón
    // =================================================
    if (ManejarTeclaCajaRapida(e))
        return;

    if (ManejarTeclaMostrador(e))
        return;

    if (TecladoConfigurationService.EsSan)
    {
        ManejarTeclaSan(e);
        return;
    }

    // =================================================
    // F5 - CONSULTAR PRODUCTO SELECCIONADO
    // =================================================
    if (e.Key == Key.F5)
    {
        e.Handled = true;
        var listBox = this.FindControl<ListBox>("CatalogoProductosListBox");
        
        if (listBox != null && listBox.SelectedItem != null)
        {
            if (DataContext is VentasViewModel viewModel)
            {
                viewModel.SeleccionarProductoCommand.Execute(listBox.SelectedItem);
            }
        }
    }

    // =================================================
    // F6 - ENVIAR EL TICKET A OTRA CAJA (cobra allá)
    // =================================================
    else if (e.Key == Key.F6)
    {
        e.Handled = true;
        if (DataContext is VentasViewModel viewModel &&
            viewModel.EnviarACobroCommand.CanExecute(null))
        {
            viewModel.EnviarACobroCommand.Execute(null);
        }
    }

    // =================================================
    // F7 - PEDIDO POR ANTICIPADO
    // Caja que solo vende: F7. Caja que cobra: Shift+F7
    // (ahí F7 sigue siendo el abono a crédito).
    // =================================================
    else if (e.Key == Key.F7 &&
             DataContext is VentasViewModel vmPedido &&
             (vmPedido.EsCajaSoloVende
                 ? e.KeyModifiers == KeyModifiers.None
                 : e.KeyModifiers == KeyModifiers.Shift))
    {
        e.Handled = true;
        if (vmPedido.GuardarPedidoAnticipadoCommand.CanExecute(null))
            vmPedido.GuardarPedidoAnticipadoCommand.Execute(null);
    }

    // =================================================
    // F9 - ENFOCAR BUSCADOR DE CLIENTES
    // =================================================
    else if (e.Key == Key.F9)
    {
        e.Handled = true;
        var buscadorCliente = this.FindControl<TextBox>("BuscadorClienteTextBox");
        
        if (buscadorCliente != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                buscadorCliente.Focus();
                buscadorCliente.SelectAll();
            }, DispatcherPriority.Input);
        }
    }

    // =================================================
    // F10 - COBRAR VENTA
    // =================================================
    else if (e.Key == Key.F10)
    {
        e.Handled = true;
        if (DataContext is VentasViewModel viewModel)
        {
            if (viewModel.CobrarCommand.CanExecute(null))
            {
                viewModel.CobrarCommand.Execute(null);
            }
        }
    }
    
    // =================================================
    // F11 - ENFOCAR BUSCADOR DE PRODUCTOS
    // =================================================
    else if (e.Key == Key.F11)
    {
        e.Handled = true;
        var buscadorProductos = this.FindControl<TextBox>("BuscadorProductosTextBox");
                   
        if (buscadorProductos != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                buscadorProductos.Focus();
                buscadorProductos.SelectAll();
            }, DispatcherPriority.Input);
        }
    }
    
    
    // =================================================
    // F12 - QUITAR LO ÚLTIMO ESCANEADO (CHG-0002)
    // =================================================
    else if (e.Key == Key.F12)
    {
        e.Handled = true;
        if (DataContext is VentasViewModel viewModel)
        {
            _ = viewModel.QuitarUltimoAgregadoAsync();
        }
    }




}
        
private void BuscadorClienteTextBox_KeyDown(object? sender, KeyEventArgs e)
{
    var listBox = this.FindControl<ListBox>("SugerenciasClientesListBox");

    if (listBox == null || !listBox.IsVisible || listBox.ItemCount == 0)
        return;

    if (e.Key == Key.Down)
    {
        e.Handled = true;
        if (listBox.SelectedIndex < listBox.ItemCount - 1)
        {
            listBox.SelectedIndex++;
        }
    }
    else if (e.Key == Key.Up)
    {
        e.Handled = true;
        if (listBox.SelectedIndex > 0)
        {
            listBox.SelectedIndex--;
        }
    }

    else if (e.Key == Key.Enter)
    {
        if (listBox.SelectedItem != null)
        {
            e.Handled = true;
            
            if (DataContext is VentasViewModel viewModel)
            {
                viewModel.SeleccionarClienteCommand.Execute(listBox.SelectedItem);

                var buscadorProductos = this.FindControl<TextBox>("BuscadorProductosTextBox");
                if (buscadorProductos != null)
                {
                    Dispatcher.UIThread.Post(() => 
                    {
                        buscadorProductos.Focus();
                        buscadorProductos.SelectAll();
                    }, DispatcherPriority.Input);
                }
            }
        }
    }
}

// Un clic sobre un cliente sugerido lo selecciona (igual que ↓ + Enter).
private void SugerenciasClientesListBox_Tapped(object? sender, Avalonia.Input.TappedEventArgs e)
{
    var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true);
    if (item?.DataContext == null) return;

    if (DataContext is VentasViewModel viewModel)
    {
        viewModel.SeleccionarClienteCommand.Execute(item.DataContext);

        var buscadorProductos = this.FindControl<TextBox>("BuscadorProductosTextBox");
        if (buscadorProductos != null)
        {
            Dispatcher.UIThread.Post(() =>
            {
                buscadorProductos.Focus();
                buscadorProductos.SelectAll();
            }, DispatcherPriority.Input);
        }
    }
}

/// <summary>
/// Ya se eligió el producto: el buscador queda vacío y con el cursor, listo
/// para escribir el siguiente sin borrar lo anterior.
/// </summary>
private void LimpiarBuscadorTrasAgregar(VentasViewModel viewModel)
{
    Dispatcher.UIThread.Post(() =>
    {
        viewModel.TextoBusqueda = string.Empty;

        if (BuscadorProductosTextBox is { } buscador)
        {
            buscador.Text = string.Empty;
            buscador.Focus();
        }
    }, DispatcherPriority.Input);
}

private void CatalogoProductosListBox_Tapped(object? sender, Avalonia.Input.TappedEventArgs e)
    {
        // Un solo clic sobre una tarjeta abre el producto.
        // Se toma el producto de la tarjeta tocada para que un clic
        // en un espacio vacío no vuelva a abrir el último seleccionado.
        var item = (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(true);
        if (item?.DataContext == null) return;

        if (DataContext is VentasViewModel viewModel)
        {
            viewModel.SeleccionarProductoCommand.Execute(item.DataContext);

            LimpiarBuscadorTrasAgregar(viewModel);
        }
    }

    private void CatalogoProductosListBox_KeyDown(object? sender, KeyEventArgs e)
    {
        var listBox = sender as ListBox;
        if (listBox == null) return;

        if (e.Key == Key.F5 || e.Key == Key.Enter)
        {
            if (listBox.SelectedItem != null)
            {
                e.Handled = true;
                
                if (DataContext is VentasViewModel viewModel)
                {
                    viewModel.SeleccionarProductoCommand.Execute(listBox.SelectedItem);

                    LimpiarBuscadorTrasAgregar(viewModel);
                }
            }
        }

        else if ((e.Key == Key.Up || e.Key == Key.Left) && listBox.SelectedIndex == 0)
        {
            e.Handled = true;
            var buscadorProductos = this.FindControl<TextBox>("BuscadorProductosTextBox");
            if (buscadorProductos != null)
            {
                Dispatcher.UIThread.Post(() => 
                {
                    buscadorProductos.Focus();
                    buscadorProductos.CaretIndex = buscadorProductos.Text?.Length ?? 0;
                }, DispatcherPriority.Input);
            }
        }
    }

    

    
    // =========================================================
    // AUTORIZACIÓN REPETIDA EN LA MISMA TERMINAL
    // =========================================================

    /// <summary>Producto por kilo escaneado o tecleado: pide el peso (o lo toma de la báscula).</summary>
    private async System.Threading.Tasks.Task<decimal?> PedirPesoAlAgregarAsync(
        ProductoCatalogo producto,
        PresentacionProducto presentacion,
        decimal precio)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var ventana = new CapturarPesoWindow(
            producto.NombreComercial,
            presentacion.NombrePresentacion,
            presentacion.UnidadMedida,
            precio);

        return await ventana.ShowDialog<bool>(owner) && ventana.PesoIngresado > 0m
            ? ventana.PesoIngresado
            : null;
    }


    private async System.Threading.Tasks.Task<bool> ConfirmarAutorizacionDuplicadaAsync(string mensaje)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return false;

        var resultado = false;

        var ventana = new Window
        {
            Title = "Autorización repetida",
            Width = 480,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#F4F6F8")
        };

        var registrar = new Button
        {
            Content = "Es otro voucher, registrar",
            Height = 46,
            Padding = new Avalonia.Thickness(18, 0),
            CornerRadius = new Avalonia.CornerRadius(12),
            Background = Avalonia.Media.Brush.Parse("#D97706"),
            Foreground = Avalonia.Media.Brushes.White,
            FontWeight = Avalonia.Media.FontWeight.Bold,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center
        };

        // Lo seguro es no registrar: Enter y Esc cancelan.
        var cancelar = new Button
        {
            Content = "No registrar",
            Height = 46,
            Padding = new Avalonia.Thickness(18, 0),
            CornerRadius = new Avalonia.CornerRadius(12),
            Background = Avalonia.Media.Brushes.White,
            BorderBrush = Avalonia.Media.Brush.Parse("#E2E8F0"),
            BorderThickness = new Avalonia.Thickness(1),
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            IsCancel = true,
            IsDefault = true
        };

        registrar.Click += (_, _) => { resultado = true; ventana.Close(); };
        cancelar.Click += (_, _) => ventana.Close();

        ventana.Content = new Border
        {
            Margin = new Avalonia.Thickness(14),
            Padding = new Avalonia.Thickness(22),
            CornerRadius = new Avalonia.CornerRadius(16),
            Background = Avalonia.Media.Brushes.White,
            Child = new StackPanel
            {
                Spacing = 16,
                Children =
                {
                    new TextBlock
                    {
                        Text = "¿Es el mismo voucher?",
                        FontSize = 19,
                        FontWeight = Avalonia.Media.FontWeight.Bold,
                        Foreground = Avalonia.Media.Brush.Parse("#0B1220")
                    },
                    new TextBlock
                    {
                        Text = mensaje,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        FontSize = 14,
                        Foreground = Avalonia.Media.Brush.Parse("#334155")
                    },
                    new TextBlock
                    {
                        Text = "Regístralo solo si el cliente pasó la tarjeta otra vez y la terminal dio un voucher nuevo con ese mismo número.",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        FontSize = 13,
                        Foreground = Avalonia.Media.Brush.Parse("#92400E")
                    },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 10,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Children = { cancelar, registrar }
                    }
                }
            }
        };

        await ventana.ShowDialog(owner);
        return resultado;
    }

}