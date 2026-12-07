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
        AvaloniaXamlLoader.Load(this);
        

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
            {
                _viewModel.SolicitarSeleccionPresentacion -=
                    OnSolicitarSeleccionPresentacion;

                _viewModel.SolicitarCambioPresentacion -=
                    OnSolicitarCambioPresentacion;

                _viewModel.SolicitarCambioContenido -=
                    OnSolicitarCambioContenido;

                _viewModel.CapturarPrecioSinCatalogo = null;

                _viewModel.SolicitarEditarCantidad -=
                    OnSolicitarEditarCantidad;

                _viewModel.SolicitarCobro -=
                    OnSolicitarCobro;

                _viewModel.SolicitarEntregaTicket -=
                    OnSolicitarEntregaTicket;

                _viewModel.SolicitarTelefonoWhatsApp -=
                    OnSolicitarTelefonoWhatsApp;

                _viewModel.SolicitarConfirmacionVentaFinalizada -=
                    OnSolicitarConfirmacionVentaFinalizada;

                _viewModel.SolicitarCambioPrecio -=
                    OnSolicitarCambioPrecio;

                _viewModel.SolicitarProductoGratis -=
                    OnSolicitarProductoGratis;

                _viewModel.SolicitarAplicarPromocion -=
                    OnSolicitarAplicarPromocion;

                _viewModel.PropertyChanged -=
                    ViewModel_PropertyChanged;
            }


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

            _viewModel.CapturarPrecioSinCatalogo =
                CapturarPrecioSinCatalogoAsync;

            _viewModel.SolicitarEditarCantidad +=
                OnSolicitarEditarCantidad;

            _viewModel.SolicitarCobro +=
                OnSolicitarCobro;

            _viewModel.SolicitarEntregaTicket +=
                OnSolicitarEntregaTicket;

            _viewModel.SolicitarTelefonoWhatsApp +=
                OnSolicitarTelefonoWhatsApp;

            _viewModel.SolicitarConfirmacionVentaFinalizada +=
                OnSolicitarConfirmacionVentaFinalizada;

            _viewModel.SolicitarCambioPrecio +=
                OnSolicitarCambioPrecio;

            _viewModel.SolicitarAutorizacionQuitarProducto =
                MostrarAutorizacionQuitarProductoAsync;

            _viewModel.ConfirmarAutorizacionDuplicadaAsync =
                ConfirmarAutorizacionDuplicadaAsync;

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
    // EDITAR CANTIDAD
    // =========================================================

    private async void OnSolicitarEditarCantidad(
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

    private async void OnSolicitarCobro()
    {
        if (_viewModel is null)
            return;


        _viewModel.CobroEnCurso = true;

        try
        {
            var owner =
                TopLevel.GetTopLevel(this)
                as Window;


            if (owner is null)
            {
                _viewModel.MensajeError =
                    "No fue posible abrir la ventana de cobro.";

                return;
            }


            // =========================================================
            // FLUJO DE COBRO
            // =========================================================

            // Ya pagada pero no se pudo terminar: se reintenta terminarla
            // (no se vuelve a cobrar). Si falla, el mensaje dice por qué.
            if (_viewModel.EsVentaPagadaSinTerminar)
            {
                await _viewModel.FinalizarVentaAsync();
                return;
            }

            // Cobro dividido: qué método se usó en la vuelta anterior y
            // cuánto estaba pagado antes, para anotarlo en la lista.
            string? metodoAnterior = null;
            var pagadoAntes = _viewModel.MontoPagadoActual;

            while (true)
            {
                if (metodoAnterior is not null &&
                    _viewModel.MontoPagadoActual > pagadoAntes)
                {
                    _viewModel.AgregarPagoRegistrado(
                        VentasViewModel.NombreMetodoPago(metodoAnterior),
                        _viewModel.MontoPagadoActual - pagadoAntes);
                }

                metodoAnterior = null;
                pagadoAntes = _viewModel.MontoPagadoActual;

                var saldoACobrar =
                    _viewModel.SaldoPendiente;

                if (saldoACobrar <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                    return;

                // =====================================================
                // SELECTOR DE MÉTODO DE PAGO
                // =====================================================

                var ventana =
                    new CobroWindow(
                        saldoACobrar,
                        _viewModel
                    );


                var resultado =
                    await ventana
                        .ShowDialog<bool>(
                            owner
                        );


                // =====================================================
                // CERRÓ / CANCELÓ TODO EL COBRO
                // =====================================================

                if (!resultado)
                    return;


                // =====================================================
                // COBRO DIVIDIDO: SE COBRA SOLO LO ELEGIDO
                // =====================================================
                //
                // Por defecto es todo lo que falta. Si el cajero puso
                // menos, ese monto es el que se cobra con el método y
                // el resto se cobra en la siguiente vuelta.
                // =====================================================

                saldoACobrar =
                    Math.Min(
                        saldoACobrar,
                        ventana.MontoACobrar > 0
                            ? ventana.MontoACobrar
                            : saldoACobrar);

                metodoAnterior =
                    ventana.MetodoSeleccionado;


                // =====================================================
                // TARJETA: ELEGIR TERMINAL (MERCADO PAGO O EXTERNA)
                // =====================================================

                if (ventana.MetodoSeleccionado == "TARJETA")
                {
                    var sinConexion =
                        _viewModel.EsVentaSinConexion ||
                        !ConexionService.EstaEnLinea;

                    var terminalesBancarias =
                        new TerminalPagoConfigurationService()
                            .ObtenerActivas();

                    var selectorTerminal =
                        new SeleccionarTerminalWindow(
                            saldoACobrar,
                            sinConexion,
                            terminalesBancarias.Count > 0);

                    // Regresó: vuelve al selector de método de pago.
                    if (!await selectorTerminal.ShowDialog<bool>(owner))
                        continue;

                    if (selectorTerminal.TerminalSeleccionada == SeleccionarTerminalWindow.MercadoPago)
                        ventana.MetodoSeleccionado = "TARJETA_MERCADOPAGO";


                    // =================================================
                    // TERMINAL BANCARIA DEL EQUIPO (MANUAL O DIRECTO)
                    // =================================================
                    //
                    // Configuración > Terminales de cobro. El cobro
                    // directo va por la red local, así que también
                    // funciona sin internet (el pago se guarda en la caja).
                    // =================================================

                    if (selectorTerminal.TerminalSeleccionada == SeleccionarTerminalWindow.Bancaria)
                    {
                        if (await CobrarConTerminalBancariaAsync(
                                owner,
                                saldoACobrar,
                                terminalesBancarias))
                            continue;

                        return;
                    }
                }

                if (ventana.MetodoSeleccionado == "TARJETA")
                {
                    // Terminales de la caja (catálogo del ERP); vacía = como antes.
                    var terminalesCaja =
                        await _viewModel.ObtenerTerminalesBancariasAsync();

                    var pagoTarjeta =
                        new PagoTarjetaExternaWindow(
                            saldoACobrar,
                            _viewModel.EsVentaSinConexion ||
                            !ConexionService.EstaEnLinea,
                            terminalesCaja);

                    var tarjetaCapturada =
                        await pagoTarjeta.ShowDialog<bool>(owner);

                    // Regresó: vuelve al selector de método de pago.
                    if (!tarjetaCapturada)
                        continue;

                    var pagoRegistrado =
                        await _viewModel.RegistrarPagoTarjetaExternaAsync(
                            pagoTarjeta.Importe,
                            pagoTarjeta.EsDebito,
                            pagoTarjeta.Autorizacion,
                            pagoTarjeta.UltimosDigitos,
                            pagoTarjeta.Terminal);

                    if (!pagoRegistrado)
                        return;

                    if (_viewModel.SaldoPendiente <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                        return;

                    // Queda saldo (pago mixto): se sigue cobrando.
                    continue;
                }


                // =====================================================
                // SIN INTERNET: SOLO EFECTIVO O TARJETA
                // =====================================================

                if (
                    ventana.MetodoSeleccionado != "EFECTIVO" &&
                    ventana.MetodoSeleccionado != "CREDITO" &&
                    (_viewModel.EsVentaSinConexion ||
                     !ConexionService.EstaEnLinea)
                )
                {
                    _viewModel.MensajeError =
                        VentasViewModel.MensajeSoloEfectivo;

                    return;
                }


                // =====================================================
                // EFECTIVO
                // =====================================================

                if (
                    ventana.MetodoSeleccionado ==
                    "EFECTIVO"
                )
                {
                    var pagoEfectivo =
                        new PagoEfectivoWindow(
                            saldoACobrar
                        );


                    var pagoConfirmado =
                        await pagoEfectivo
                            .ShowDialog<bool>(
                                owner
                            );


                    // =================================================
                    // CANCELÓ EFECTIVO
                    // =================================================
                    //
                    // Regresamos al selector de método de pago.
                    // =================================================

                    if (!pagoConfirmado)
                        continue;


                    // =================================================
                    // REGISTRAR PAGO
                    // =================================================

                    var pagoRegistrado =
                        await _viewModel
                            .RegistrarPagoEfectivoAsync(
                                pagoEfectivo.ImporteAplicado,
                                pagoEfectivo.CantidadRecibida,
                                pagoEfectivo.Cambio
                            );


                    if (!pagoRegistrado)
                        return;


                    // =================================================
                    // VALIDAR SI LA VENTA TERMINÓ O QUEDA SALDO
                    // =================================================

                    if (_viewModel.SaldoPendiente <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                        return;

                    // Queda saldo restante (pago mixto) -> continuar cobrando
                    continue;
                }
                
                
                // =====================================================
                // TRANSFERENCIA
                // =====================================================

                if (
                    ventana.MetodoSeleccionado ==
                    "TRANSFERENCIA"
                )
                {
                    // =================================================
                    // VALIDAR VENTA
                    // =================================================

                    if (_viewModel.IdVentaActual <= 0)
                    {
                        _viewModel.MensajeError =
                            "No existe una venta activa para cobrar.";

                        return;
                    }


                    // =================================================
                    // MOSTRAR DATOS PARA TRANSFERENCIA
                    // =================================================

                    var pagoTransferencia =
                        new PagoTransferenciaWindow(
                            saldoACobrar
                        );


                    var transferenciaConfirmada =
                        await pagoTransferencia
                            .ShowDialog<bool>(
                                owner
                            );


                    // =================================================
                    // CANCELÓ / REGRESÓ
                    // =================================================
                    //
                    // Volvemos al selector de método de pago.
                    // La venta continúa exactamente como estaba.
                    // =================================================

                    if (!transferenciaConfirmada)
                        continue;

// =================================================
// REGISTRAR TRANSFERENCIA
// =================================================

                    var pagoRegistrado =
                        await _viewModel
                            .RegistrarPagoTransferenciaAsync(
                                saldoACobrar
                            );


                    if (!pagoRegistrado)
                    {
                        /*
                         * El ViewModel ya dejó el motivo en MensajeError.
                         *
                         * IMPORTANTE:
                         * No intentamos registrar automáticamente
                         * una segunda transferencia.
                         */

                        return;
                    }


                    // =================================================
                    // VALIDAR SI LA VENTA TERMINÓ O QUEDA SALDO
                    // =================================================

                    if (_viewModel.SaldoPendiente <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                        return;

                    // Queda saldo restante (pago mixto) -> continuar cobrando
                    continue;
                }


                // =====================================================
                // CRÉDITO
                // =====================================================

                if (
                    ventana.MetodoSeleccionado ==
                    "CREDITO"
                )
                {
                    // =================================================
                    // FINALIZAR VENTA A CRÉDITO
                    // =================================================
                    //
                    // Este método:
                    //
                    // 1. Actualiza tipo_venta = CREDITO.
                    // 2. Conserva al cliente seleccionado.
                    // 3. Llama FinalizarVentaAsync().
                    // 4. El backend vuelve a validar el crédito.
                    // 5. Genera REMISIÓN PPD + CARGO.
                    // 6. Descuenta inventario.
                    // 7. Genera ticket.
                    // =================================================

                    var ventaCreditoFinalizada =
                        await _viewModel
                            .FinalizarVentaCreditoAsync();


                    // =================================================
                    // ERROR / RECHAZO
                    // =================================================

                    if (!ventaCreditoFinalizada)
                    {
                        /*
                         * No hacemos retry automático.
                         *
                         * MensajeError contendrá el motivo
                         * entregado por backend.
                         */

                        return;
                    }


                    // =================================================
                    // VENTA A CRÉDITO TERMINADA
                    // =================================================

                    return;
                }
                
                
                // =====================================================
                // TARJETA / MERCADO PAGO
                // =====================================================

                if (
                    ventana.MetodoSeleccionado ==
                    "TARJETA_MERCADOPAGO"
                )
                {
                    // =================================================
                    // VALIDAR VENTA
                    // =================================================

                    if (_viewModel.IdVentaActual <= 0)
                    {
                        _viewModel.MensajeError =
                            "No existe una venta activa para cobrar.";

                        return;
                    }


                    try
                    {
                        // =================================================
                        // 1. CONSULTAR TERMINALES MERCADO PAGO
                        // =================================================
                       
                        Console.WriteLine("====================================");
                        Console.WriteLine("MP: CONSULTANDO TERMINALES...");
                        Console.WriteLine($"ID VENTA: {_viewModel.IdVentaActual}");
                        Console.WriteLine("====================================");
                        

                        var terminales =
                            await _mercadoPagoService
                                .ObtenerTerminalesAsync(
                                    _viewModel.IdVentaActual
                                );
                        
                        Console.WriteLine("====================================");
                        Console.WriteLine("MP: RESPUESTA DE TERMINALES RECIBIDA");
                        Console.WriteLine($"RES: {terminales.Res}");
                        Console.WriteLine($"MSG: {terminales.Msg}");
                        Console.WriteLine(
                            $"TERMINALES: {terminales.Data?.Terminales.Count ?? 0}"
                        );
                        Console.WriteLine("====================================");


                        if (
                            terminales.Data is null
                            ||
                            terminales.Data.Terminales.Count == 0
                        )
                        {
                            _viewModel.MensajeError =
                                "No existen terminales Mercado Pago disponibles.";

                            continue;
                        }


                        // =================================================
                        // 2. DETERMINAR TERMINAL
                        // =================================================

                        var terminalSeleccionada =
                            terminales.Data.Terminales.Count == 1
                                ? terminales.Data.Terminales[0]
                                : null;


                        // =================================================
                        // 3. SI HAY VARIAS → MOSTRAR SELECTOR
                        // =================================================

                        if (terminalSeleccionada is null)
                        {
                            var selectorTerminal =
                                new MercadoPagoTerminalWindow(
                                    saldoACobrar,
                                    terminales
                                );


                            var terminalConfirmada =
                                await selectorTerminal
                                    .ShowDialog<bool>(
                                        owner
                                    );


                            // Canceló selección de terminal.
                            // Regresamos al selector Efectivo/Tarjeta/etc.
                            if (!terminalConfirmada)
                                continue;


                            terminalSeleccionada =
                                selectorTerminal
                                    .TerminalSeleccionada;


                            if (terminalSeleccionada is null)
                            {
                                _viewModel.MensajeError =
                                    "No se seleccionó una terminal Mercado Pago.";

                                continue;
                            }
                        }


                        // =================================================
                        // 4. ABRIR PROCESAMIENTO DE MERCADO PAGO
                        // =================================================

                        var pagoMercadoPago =
                            new MercadoPagoPagoWindow(
                                _viewModel.IdVentaActual,
                                terminalSeleccionada.IdTpvBancaria,
                                saldoACobrar,
                                terminalSeleccionada.NombreVisual
                            );


                        await pagoMercadoPago
                            .ShowDialog(
                                owner
                            );


                        // =================================================
                        // 5. OBTENER RESULTADO
                        // =================================================

                        var resultadoMercadoPago =
                            pagoMercadoPago.Resultado;


                        if (resultadoMercadoPago is null)
                        {
                            /*
                             * No tenemos confirmación de pago.
                             *
                             * MUY IMPORTANTE:
                             *
                             * No registramos ningún pago aquí.
                             * No finalizamos la venta.
                             * No volvemos a cobrar automáticamente.
                             */

                            _viewModel.MensajeError =
                                "No fue posible confirmar el resultado del pago con Mercado Pago.";

                            return;
                        }


                        // =================================================
                        // 6. REQUIERE CONCILIACIÓN
                        // =================================================

                        if (resultadoMercadoPago.RequiereConciliacion)
                        {
                            /*
                             * Puede existir un pago real en Mercado Pago
                             * cuyo estado local todavía no conocemos.
                             *
                             * NO permitir un segundo cobro automático.
                             */

                            _viewModel.MensajeError =
                                string.IsNullOrWhiteSpace(
                                    resultadoMercadoPago.Mensaje
                                )
                                    ? "El estado del pago requiere verificación. No vuelva a cobrar la venta."
                                    : resultadoMercadoPago.Mensaje;

                            return;
                        }


                        // =================================================
                        // 7. PAGO APROBADO Y REGISTRADO
                        // =================================================

                        if (resultadoMercadoPago.PagoRegistrado)
                        {
                            /*
                             * IMPORTANTE:
                             *
                             * estado_orden.php YA insertó el pago en:
                             *
                             * tr_pos_ventas_pagos
                             *
                             * Recargamos la venta actual para reflejar
                             * el nuevo monto pagado y saldo en memoria.
                             */

                            await _viewModel
                                .CargarVentaActualAsync();

                            if (
                                resultadoMercadoPago.PagoCompleto
                                ||
                                _viewModel.SaldoPendiente <= 0
                            )
                            {
                                var finalizada =
                                    await _viewModel
                                        .FinalizarVentaAsync();

                                if (!finalizada)
                                {
                                    /*
                                     * El dinero YA fue cobrado.
                                     *
                                     * Si falla la finalización:
                                     *
                                     * NO volver a cobrar.
                                     *
                                     * CargarVentaActualAsync() podrá recuperar
                                     * posteriormente la venta pagada pendiente
                                     * de finalizar.
                                     */

                                    return;
                                }

                                return;
                            }
                            else
                            {
                                // Queda saldo restante (pago mixto) -> continuar cobrando
                                continue;
                            }
                        }


                        // =================================================
                        // 8. CANCELADO / RECHAZADO / EXPIRADO
                        // =================================================

                        if (
                            resultadoMercadoPago.Cancelado
                            ||
                            resultadoMercadoPago.Rechazado
                            ||
                            resultadoMercadoPago.Expirado
                        )
                        {
                            /*
                             * No existe pago aplicado en NovaCore.
                             *
                             * La venta continúa BORRADOR.
                             *
                             * Regresamos al selector para permitir:
                             *
                             * - volver a intentar tarjeta;
                             * - elegir efectivo;
                             * - elegir crédito;
                             * - etc.
                             */

                            _viewModel.MensajeError =
                                resultadoMercadoPago.Mensaje;

                            continue;
                        }


                        // =================================================
                        // 9. ESTADO NO CONCLUYENTE
                        // =================================================

                        _viewModel.MensajeError =
                            string.IsNullOrWhiteSpace(
                                resultadoMercadoPago.Mensaje
                            )
                                ? "No fue posible determinar el estado final del pago."
                                : resultadoMercadoPago.Mensaje;

                        return;
                    }
                    catch (MercadoPagoException ex)
                    {
                        Console.WriteLine("====================================");
                        Console.WriteLine("ERROR MERCADO PAGO");
                        Console.WriteLine(ex.ToString());
                        Console.WriteLine("====================================");
                        
                        _viewModel.MensajeError =
                            ex.Message;

                        continue;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("====================================");
                        Console.WriteLine("ERROR GENERAL MERCADO PAGO");
                        Console.WriteLine(ex.ToString());
                        Console.WriteLine("====================================");
                        
                        _viewModel.MensajeError =
                            $"No fue posible procesar el pago con Mercado Pago: {ex.Message}";

                        return;
                    }
                }
                
            }
        }
        finally
        {
            /*
             * Si:
             *
             * - cerró Cobro
             * - canceló efectivo
             * - terminó correctamente
             * - terminó crédito
             *
             * siempre dejamos el POS preparado
             * para el siguiente escaneo.
             */

            _viewModel.CobroEnCurso = false;
            _viewModel.IntentarPasarVentaAlServidor();

            EnfocarBuscadorProductos();
        }
    }


    // =========================================================
    // COBRO CON TERMINAL BANCARIA (MANUAL O DIRECTO)
    // =========================================================
    //
    // Devuelve true  -> volver al selector de método de pago
    //                   (canceló, rechazo, o queda saldo).
    // Devuelve false -> terminar el flujo de cobro (venta
    //                   finalizada, error o resultado incierto).
    //
    // El pago se registra en el ERP SOLO si quedó aprobado.
    // =========================================================

    private async Task<bool> CobrarConTerminalBancariaAsync(
        Window owner,
        decimal saldoACobrar,
        System.Collections.Generic.List<
            NovaCoreESDM.Models.Configuration.TerminalPagoConfiguration> terminales)
    {
        var ventana =
            new PagoTarjetaTerminalWindow(
                saldoACobrar,
                NovaCoreESDM.Services.TerminalPago.TerminalPagoClient.ClaveVenta(
                    _viewModel.IdVentaActual,
                    _viewModel.UuidVentaActual),
                _viewModel.FolioVentaActual,
                terminales
            );


        var confirmado =
            await ventana
                .ShowDialog<bool>(
                    owner
                );


        var resultado =
            ventana.Resultado;


        // Operación incierta: el cliente pudo haber pagado.
        // No se registra nada y NO se permite cobrar de nuevo.
        if (resultado is { RequiereVerificacion: true })
        {
            _viewModel.MensajeError =
                resultado.Mensaje;

            return false;
        }


        // Volvió atrás, rechazo o cancelación: la venta sigue igual.
        if (!confirmado || resultado is null || !resultado.Aprobado)
            return true;


        var registrado =
            await _viewModel
                .RegistrarPagoTarjetaAsync(
                    resultado
                );


        // MensajeError ya trae el motivo. Si la terminal cobró y no se
        // pudo registrar, el reintento reanuda ese cobro (no cobra otra vez).
        if (!registrado)
            return false;


        if (_viewModel.SaldoPendiente <= 0 ||
            _viewModel.VentaFinalizadaCorrectamente)
            return false;


        // Pago mixto: queda saldo.
        return true;
    }


    // =========================================================
    // ENTREGA DE TICKET
    // =========================================================

    private async Task<string?> OnSolicitarEntregaTicket(
        TicketVenta ticket)
    {
        var owner =
            TopLevel.GetTopLevel(this)
            as Window;


        if (owner is null)
            return null;


        var ventana =
            new EntregaTicketWindow(
                ticket.FolioTicket,
                ticket.Total
            );


        var resultado =
            await ventana
                .ShowDialog<bool>(
                    owner
                );


        if (!resultado)
            return null;


        return
            ventana.OpcionSeleccionada;
    }


    // =========================================================
    // SOLICITAR TELÉFONO PARA WHATSAPP
    // =========================================================

    private async Task<string?>
        OnSolicitarTelefonoWhatsApp()
    {
        var owner =
            TopLevel.GetTopLevel(this)
            as Window;


        if (owner is null)
            return null;


        var ventana =
            new EnviarWhatsAppWindow();


        var resultado =
            await ventana
                .ShowDialog<bool>(
                    owner
                );


        if (!resultado)
            return null;


        return
            ventana.Telefono;
    }


// =========================================================
    // CONFIRMACIÓN DE VENTA FINALIZADA
    // =========================================================

    private async Task OnSolicitarConfirmacionVentaFinalizada(
        string folioTicket)
    {

        if (_viewModel is not null)
        {
            _viewModel.TextoBusqueda = string.Empty;
            _viewModel.TextoBusquedaCliente = string.Empty;


            if (_viewModel.QuitarClienteCommand != null && _viewModel.QuitarClienteCommand.CanExecute(null))
            {
                _viewModel.QuitarClienteCommand.Execute(null);
            }
        }

        var buscadorCliente = this.FindControl<TextBox>("BuscadorClienteTextBox");
        if (buscadorCliente != null)
        {
            buscadorCliente.Text = string.Empty;
        }

        var buscadorProductos = this.FindControl<TextBox>("BuscadorProductosTextBox");
        if (buscadorProductos != null)
        {
            buscadorProductos.Text = string.Empty;
        }

        var owner =
            TopLevel.GetTopLevel(this)
            as Window;

        if (owner is null)
            return;

        var ventana =
            new VentaFinalizadaWindow(
                folioTicket
            );

        await ventana
            .ShowDialog(
                owner
            );
    }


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
        {
            
            _viewModel.SolicitarSeleccionPresentacion -=
                OnSolicitarSeleccionPresentacion;


            _viewModel.SolicitarEditarCantidad -=
                OnSolicitarEditarCantidad; 


            _viewModel.SolicitarCobro -=
                OnSolicitarCobro;


            _viewModel.SolicitarEntregaTicket -=
                OnSolicitarEntregaTicket;


            _viewModel.SolicitarTelefonoWhatsApp -=
                OnSolicitarTelefonoWhatsApp;


            _viewModel.SolicitarConfirmacionVentaFinalizada -=
                OnSolicitarConfirmacionVentaFinalizada;
            
            _viewModel.SolicitarCambioPrecio -=
                OnSolicitarCambioPrecio;

            _viewModel.SolicitarProductoGratis -=
                OnSolicitarProductoGratis;

            _viewModel.PropertyChanged -=
                ViewModel_PropertyChanged;
        }


        _viewModel =
            null;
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
        if (e.PropertyName != nameof(VentasViewModel.Productos))
            return;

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