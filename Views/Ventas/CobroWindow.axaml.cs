using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NovaCoreESDM.ViewModels.Ventas;

namespace NovaCoreESDM.Views.Ventas;

public partial class CobroWindow : Window
{
    // =========================================================
    // PROPIEDADES
    // =========================================================

    public decimal TotalVenta { get; private set; }

    public string? MetodoSeleccionado { get; set; }

    /// <summary>
    /// Cuánto se cobra con el método elegido (por defecto, todo lo que falta).
    /// Si es menos, el resto se cobra después con otro método (pago dividido).
    /// </summary>
    public decimal MontoACobrar { get; private set; }

    /// <summary>true = se eligió «2 tarjetas» (MontoACobrar es la primera).</summary>
    public bool DosTarjetas { get; private set; }


    // =========================================================
    // VIEWMODEL DE LA VENTA
    // =========================================================

    private readonly VentasViewModel _viewModel;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public CobroWindow(
        decimal totalVenta,
        VentasViewModel viewModel)
    {
        InitializeComponent();


        TotalVenta =
            totalVenta;


        _viewModel =
            viewModel;


        if (_viewModel.TienePagosParciales)
        {
            TextoEtiquetaTotal.Text =
                "Saldo restante a pagar";

            TextoSubtituloTotal.Text =
                $"Total: ${_viewModel.Total:N2} | Pagado: ${_viewModel.MontoPagadoActual:N2}";

            TextoTotal.Text =
                $"${totalVenta:N2}";
        }
        else
        {
            TextoTotal.Text =
                $"${totalVenta:N2}";
        }


        // =====================================================
        // COBRO DIVIDIDO
        // =====================================================

        MontoACobrar = totalVenta;
        PonerMonto(totalVenta);

        if (_viewModel.PagosRegistrados.Count > 0)
        {
            PanelPagosRegistrados.IsVisible = true;
            TextoPagosRegistrados.Text =
                $"Pagos registrados:   {_viewModel.TextoPagosRegistrados}";
        }
        else if (_viewModel.TienePagosParciales)
        {
            PanelPagosRegistrados.IsVisible = true;
            TextoPagosRegistrados.Text =
                $"Ya se pagaron ${_viewModel.MontoPagadoActual:N2} de esta venta.";
        }


        // Pagos ya registrados en el servidor: se pueden quitar si se
        // capturaron por error (SQL 254).
        if (_viewModel.MontoPagadoActual > 0m)
            Opened += async (_, _) => await CargarPagosAsync();


        // Sin internet: efectivo, o tarjeta cobrada en la terminal y
        // capturada a mano (autorización del voucher).
        if (_viewModel.EsVentaSinConexion ||
            !NovaCoreESDM.Services.Offline.ConexionService.EstaEnLinea)
        {
            BotonTransferencia.IsEnabled = false;
            BotonDeposito.IsEnabled = false;
            BotonSaldo.IsEnabled = false;

            TextoDetalleTarjeta.Text = "Terminal externa (datos del voucher)";

            Opened += (_, _) =>
                MostrarMensaje(
                    "Sin conexión: efectivo, tarjeta (capturando el voucher) o crédito (con la información de crédito guardada en la caja). La venta se guarda en la caja y se envía sola cuando regrese el internet.",
                    esInformativo: true);
        }

        // Al entrar al monto (clic o Tab) se selecciona todo: lo que se
        // escriba lo reemplaza completo, sin dejar dígitos sueltos.
        CajaMonto.GotFocus += (_, _) =>
            Dispatcher.UIThread.Post(() => CajaMonto.SelectAll(), DispatcherPriority.Input);

        // Arranca con Efectivo enfocado para cobrar solo con teclado.
        // Si falta la segunda de 2 tarjetas, con Tarjeta enfocada.
        var segundaTarjeta = _viewModel.SegundaTarjetaPendiente;

        Opened +=
            (_, _) =>
            {
                if (segundaTarjeta)
                    MostrarMensaje(
                        $"Falta cobrar ${totalVenta:N2} con la SEGUNDA tarjeta: presiona 2 (Tarjeta).",
                        esInformativo: true);

                Dispatcher.UIThread.Post(
                    () => (segundaTarjeta ? BotonTarjeta : BotonEfectivo).Focus(NavigationMethod.Directional),
                    DispatcherPriority.Input);
            };
    }


    // =========================================================
    // TECLADO
    // =========================================================
    //
    // 1-4   : elige el método directamente.
    // Flechas: se mueve entre las 4 tarjetas (cuadrícula 2 x 2).
    // Enter : lo resuelve el propio botón enfocado.
    // Esc   : lo resuelve el botón Cerrar (IsCancel).
    // =========================================================

    protected override void OnKeyDown(
        KeyEventArgs e)
    {
        // Escribiendo el monto: los números son del monto, no atajos.
        // Enter cobra con Efectivo (lo más común).
        if (CajaMonto.IsFocused)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                BotonEfectivo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                return;
            }

            base.OnKeyDown(e);
            return;
        }

        if (e.Key is Key.D7 or Key.NumPad7)
        {
            e.Handled = true;
            if (BotonDosTarjetas.IsEnabled)
                BotonDosTarjetas.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return;
        }

        var metodos =
            new[]
            {
                BotonEfectivo,
                BotonTarjeta,
                BotonTransferencia,
                BotonCredito,
                BotonSaldo,
                BotonDeposito
            };


        var indiceNumero =
            e.Key switch
            {
                Key.D1 or Key.NumPad1 => 0,
                Key.D2 or Key.NumPad2 => 1,
                Key.D3 or Key.NumPad3 => 2,
                Key.D4 or Key.NumPad4 => 3,
                Key.D5 or Key.NumPad5 => 4,
                Key.D6 or Key.NumPad6 => 5,
                _ => -1
            };


        if (indiceNumero >= 0 && !metodos[indiceNumero].IsEnabled)
        {
            e.Handled = true;
            return;
        }

        if (indiceNumero >= 0)
        {
            e.Handled = true;

            metodos[indiceNumero].Focus(NavigationMethod.Directional);

            metodos[indiceNumero].RaiseEvent(
                new RoutedEventArgs(Button.ClickEvent));

            return;
        }


        var actual =
            Array.FindIndex(
                metodos,
                b => b.IsFocused);


        if (actual >= 0)
        {
            var destino =
                e.Key switch
                {
                    Key.Right when actual < 4 && actual % 2 == 0 => actual + 1,
                    Key.Left when actual < 4 && actual % 2 == 1 => actual - 1,
                    Key.Down when actual < 2 => actual + 2,
                    Key.Down when actual is 2 or 3 => 4,
                    Key.Up when actual == 4 => 2,
                    Key.Up when actual >= 2 => actual - 2,
                    _ => -1
                };


            if (destino >= 0)
            {
                e.Handled = true;

                metodos[destino].Focus(NavigationMethod.Directional);

                return;
            }
        }


        base.OnKeyDown(e);
    }


    // =========================================================
    // MENSAJES EN PANTALLA
    // =========================================================

    private void MostrarMensaje(
        string? mensaje,
        bool esInformativo = false)
    {
        BannerMensaje.IsVisible =
            !string.IsNullOrWhiteSpace(mensaje);

        BannerMensaje.Classes.Set(
            "info",
            esInformativo);

        TextoMensaje.Text =
            mensaje;
    }


    // =========================================================
    // MONTO A COBRAR CON EL MÉTODO (COBRO DIVIDIDO)
    // =========================================================

    private bool _ajustandoMonto;

    private void PonerMonto(decimal monto)
    {
        monto = Math.Clamp(Math.Round(monto, 2), 0m, TotalVenta);

        _ajustandoMonto = true;
        CajaMonto.Text = monto.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        _ajustandoMonto = false;

        Actualizar();
    }

    private bool LeerMonto(out decimal monto) =>
        decimal.TryParse(
            (CajaMonto.Text ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim(),
            System.Globalization.NumberStyles.Number,
            System.Globalization.CultureInfo.InvariantCulture,
            out monto);

    private void Actualizar()
    {
        var valido = LeerMonto(out var monto) && monto > 0m && monto <= TotalVenta + 0.005m;

        if (valido)
            MontoACobrar = Math.Round(Math.Min(monto, TotalVenta), 2);

        var parcial = valido && MontoACobrar < TotalVenta;

        TextoAyudaMonto.Text =
            !valido
                ? $"Escribe un monto entre $0.01 y ${TotalVenta:N2}."
                : parcial
                    ? $"Pago dividido: se cobrarán ${MontoACobrar:N2} con el método que elijas y quedarán ${TotalVenta - MontoACobrar:N2} por cobrar" +
                      (VentasViewModel.VentaMixtaCreditoHabilitada ? " (con otro método o a crédito)." : ".")
                    : VentasViewModel.VentaMixtaCreditoHabilitada
                        ? "Para dividir el pago, escribe una parte y elige el método. Lo que falte se cobra después con otro método o se deja a crédito."
                        : "Para dividir el pago, escribe una parte y elige el método. Lo que falte se cobra después con otro método.";

        TextoAyudaMonto.Foreground = Avalonia.Media.Brush.Parse(
            !valido ? "#B91C1C" : parcial ? "#15803D" : "#64748B");

        // El crédito es por lo que falta: toda la venta o, si ya se dio un
        // abono de contado, el resto (venta mixta).
        var mixtaPermitida = VentasViewModel.VentaMixtaCreditoHabilitada;
        BotonCredito.IsEnabled =
            _creditoPermitido && valido && !parcial &&
            (mixtaPermitida || !_viewModel.TienePagosParciales);

        var mixta = mixtaPermitida && _viewModel.TienePagosParciales;
        TextoTituloCredito.Text = mixta ? "Resto a crédito" : "Crédito";
        TextoDetalleCredito.Text = mixta
            ? $"Abono ${_viewModel.MontoPagadoActual:N2} y ${TotalVenta:N2} a crédito"
            : "Usar línea de crédito del cliente";
    }

    private bool _creditoPermitido = true;

    private void Monto_TextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_ajustandoMonto)
            Actualizar();
    }

    private void MontoTodo_Click(object? sender, RoutedEventArgs e) => PonerMonto(TotalVenta);

    private void MontoMitad_Click(object? sender, RoutedEventArgs e) => PonerMonto(Math.Round(TotalVenta / 2m, 2));

    private void MontoFijo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag } &&
            decimal.TryParse(tag, System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var monto))
            PonerMonto(Math.Min(monto, TotalVenta));
    }

    /// <summary>
    /// Monto válido y, si es un pago PARCIAL, confirmado por el cajero.
    /// En producción se registraron pagos con un dígito de menos (300.24 →
    /// 30.24) sin que nadie lo notara: un cobro por menos del total siempre
    /// se pregunta antes de registrarse.
    /// </summary>
    private async System.Threading.Tasks.Task<bool> MontoConfirmadoAsync(string metodo)
    {
        if (!MontoValido())
            return false;

        if (MontoACobrar >= TotalVenta - 0.005m)
            return true;

        var confirmado = await ConfirmarPagoParcialAsync(metodo, MontoACobrar, TotalVenta);

        if (!confirmado)
        {
            CajaMonto.Focus();
            CajaMonto.SelectAll();
        }

        return confirmado;
    }


    private async System.Threading.Tasks.Task<bool> ConfirmarPagoParcialAsync(string metodo, decimal monto, decimal total)
    {
        var resultado = false;

        var ventana = new Window
        {
            Title = "Pago dividido",
            Width = 470,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#F4F6F8")
        };

        Button Boton(string texto, string fondo, string letra) => new()
        {
            Content = texto,
            Height = 50,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
            CornerRadius = new Avalonia.CornerRadius(14),
            Background = Avalonia.Media.Brush.Parse(fondo),
            Foreground = Avalonia.Media.Brush.Parse(letra),
            FontSize = 15,
            FontWeight = Avalonia.Media.FontWeight.Bold
        };

        var corregir = Boton("No, corregir (Enter)", "#FFFFFF", "#0F172A");
        var cobrar = Boton($"Sí, cobrar ${monto:N2} (S)", "#B45309", "#FFFFFF");

        corregir.Click += (_, _) => ventana.Close();
        cobrar.Click += (_, _) => { resultado = true; ventana.Close(); };

        var botones = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 12 };
        botones.Children.Add(corregir);
        Grid.SetColumn(cobrar, 1);
        botones.Children.Add(cobrar);

        ventana.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(24, 20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "¿COBRAR SOLO UNA PARTE?",
                    Foreground = Avalonia.Media.Brush.Parse("#B45309"),
                    FontSize = 11,
                    FontWeight = Avalonia.Media.FontWeight.Bold,
                    LetterSpacing = 1.4
                },
                new TextBlock
                {
                    Text = $"${monto:N2} de ${total:N2}",
                    Foreground = Avalonia.Media.Brush.Parse("#0F172A"),
                    FontSize = 30,
                    FontWeight = Avalonia.Media.FontWeight.Bold
                },
                new TextBlock
                {
                    Text = $"Se registrarán ${monto:N2} con {metodo} y quedarán ${total - monto:N2} por cobrar con otro método. " +
                           "Revisa que el monto esté bien escrito.",
                    Foreground = Avalonia.Media.Brush.Parse("#475569"),
                    FontSize = 13,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                botones
            }
        };

        // Enter corrige (lo más seguro); confirmar es clic o la tecla S.
        ventana.KeyDown += (_, ev) =>
        {
            if (ev.Key is Key.Enter or Key.Escape)
            {
                ev.Handled = true;
                ventana.Close();
            }
            else if (ev.Key == Key.S)
            {
                ev.Handled = true;
                resultado = true;
                ventana.Close();
            }
        };

        ventana.Opened += (_, _) => corregir.Focus();

        await ventana.ShowDialog(this);
        return resultado;
    }


    /// <summary>false = el monto no es válido (se muestra el motivo).</summary>
    private bool MontoValido()
    {
        if (LeerMonto(out var monto) && monto > 0m && monto <= TotalVenta + 0.005m)
        {
            MontoACobrar = Math.Round(Math.Min(monto, TotalVenta), 2);
            return true;
        }

        MostrarMensaje($"Escribe cuánto se cobra con este método (de $0.01 a ${TotalVenta:N2}).");
        CajaMonto.Focus();
        CajaMonto.SelectAll();
        return false;
    }


    // =========================================================
    // EFECTIVO
    // =========================================================

    private async void Efectivo_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!await MontoConfirmadoAsync("Efectivo"))
            return;

        MetodoSeleccionado =
            "EFECTIVO";


        Close(true);
    }
    
    // =========================================================
    // TRANSFERENCIA
    // =========================================================
    
        private async void Transferencia_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!await MontoConfirmadoAsync("Transferencia"))
            return;

        MetodoSeleccionado =
            "TRANSFERENCIA";

        Close(true);
    }


    // =========================================================
    // DEPÓSITO BANCARIO (se registra como transferencia tipo DEPOSITO)
    // =========================================================

    private async void Deposito_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!await MontoConfirmadoAsync("Depósito"))
            return;

        MetodoSeleccionado =
            "DEPOSITO";

        Close(true);
    }
    
    
    // =========================================================
// TARJETA / MERCADO PAGO
// =========================================================

    private async void Tarjeta_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!await MontoConfirmadoAsync("Tarjeta"))
            return;

        MetodoSeleccionado =
            "TARJETA";


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "PAGO CON TARJETA SELECCIONADO");

        Console.WriteLine(
            $"TOTAL: ${TotalVenta:N2}");

        Console.WriteLine(
            "====================================");


        // =====================================================
        // REGRESAR A VENTASVIEW
        // =====================================================
        //
        // IMPORTANTE:
        //
        // Aquí NO:
        //
        // - Creamos la orden Mercado Pago.
        // - Registramos un pago.
        // - Finalizamos la venta.
        //
        // Únicamente indicamos qué método seleccionó
        // el cajero.
        //
        // VentasView será quien:
        //
        // 1. Consulte las terminales disponibles.
        // 2. Permita seleccionar la Point.
        // 3. Abra MercadoPagoPagoWindow.
        // 4. Espere la confirmación real del pago.
        // 5. Finalice la venta únicamente después
        //    de que el backend confirme el pago.
        // =====================================================

        Close(true);
    }


    // =========================================================
    // 2 TARJETAS
    // =========================================================
    //
    // Pregunta cuánto se cobra en la primera tarjeta y sigue el flujo
    // normal de Tarjeta con ese monto. Al terminar, la ventana de cobro
    // vuelve con el resto y avisa que falta la segunda tarjeta.
    // =========================================================

    private async void DosTarjetas_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (TotalVenta < 0.02m)
        {
            MostrarMensaje("El monto es muy chico para dividirlo en 2 tarjetas.");
            return;
        }

        var primera = await DosTarjetasDialogos.PedirMontoPrimeraAsync(this, TotalVenta);

        if (primera is null)
            return;

        PonerMonto(primera.Value);
        MontoACobrar = primera.Value;

        DosTarjetas = true;
        MetodoSeleccionado = "TARJETA";

        Close(true);
    }


    // =========================================================
    // SALDO DEL CLIENTE (monedero)
    // =========================================================
    //
    // El cliente y cuánto se usa se eligen en PagoSaldoWindow (FlujoCobro).
    // Se combina con otros métodos: lo que falte se cobra después.
    // =========================================================

    private void Saldo_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!MontoValido())
            return;

        MetodoSeleccionado =
            "SALDO";

        Close(true);
    }


    // =========================================================
    // CRÉDITO
    // =========================================================

    /// <summary>
    /// Busca y asigna el cliente a la venta sin salir del cobro. Llega
    /// escrito el nombre que trae el ticket enviado. true = ya hay cliente.
    /// </summary>
    private async System.Threading.Tasks.Task<bool> ElegirClienteCreditoAsync()
    {
        var envio = _viewModel.EnvioActual;
        var nombre = !string.IsNullOrWhiteSpace(envio?.Cliente) ? envio!.Cliente : envio?.Alias;

        var ventana = new ClienteCreditoWindow(nombre);

        if (!await ventana.ShowDialog<bool>(this) || ventana.Cliente is null)
            return false;

        MostrarMensaje("Asignando el cliente a la venta…", esInformativo: true);

        await _viewModel.SeleccionarClienteCommand.ExecuteAsync(ventana.Cliente);

        MostrarMensaje(null);

        if (_viewModel.ClientePosSeleccionado?.Id != ventana.Cliente.Id)
        {
            MostrarMensaje(string.IsNullOrWhiteSpace(_viewModel.MensajeError)
                ? "No fue posible asignar el cliente a la venta."
                : _viewModel.MensajeError);
            return false;
        }

        return true;
    }


    private async void Credito_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (!MontoValido())
            return;

        if (_viewModel.TienePagosParciales && !VentasViewModel.VentaMixtaCreditoHabilitada)
        {
            MostrarMensaje("El crédito es por el total de la venta: no se puede combinar con otros pagos.");
            return;
        }

        if (MontoACobrar < TotalVenta)
        {
            MostrarMensaje(_viewModel.TienePagosParciales
                ? $"A crédito se deja todo lo que falta (${TotalVenta:N2}). Para dar otro abono, cóbralo primero con otro método."
                : "Para dar un abono inicial, cóbralo primero con otro método; después elige «Resto a crédito».");
            return;
        }

        // Venta mixta sin internet: el abono ya está cobrado, pero el resto a
        // crédito necesita al servidor.
        if (_viewModel.TienePagosParciales &&
            (_viewModel.EsVentaSinConexion || !NovaCoreESDM.Services.Offline.ConexionService.EstaEnLinea))
        {
            MostrarMensaje("Sin internet no se puede dejar el resto a crédito. Cobra lo que falta con otro método o espera a que regrese el internet.");
            return;
        }

        try
        {
            // =====================================================
            // SIN CLIENTE (ticket de otra caja, etc.): se elige aquí
            // =====================================================

            if (_viewModel.ClientePosSeleccionado is null &&
                !await ElegirClienteCreditoAsync())
                return;


            // =====================================================
            // CONSULTAR CRÉDITO
            // =====================================================

            MostrarMensaje(
                "Consultando el crédito del cliente…",
                esInformativo: true);


            var resultado =
                await _viewModel
                    .ObtenerCreditoActualAsync();


            MostrarMensaje(null);


            if (
                resultado is null ||
                resultado.Data is null
            )
            {
                Console.WriteLine(
                    "====================================");

                Console.WriteLine(
                    "NO FUE POSIBLE CONSULTAR EL CRÉDITO");

                Console.WriteLine(
                    _viewModel.MensajeError);

                Console.WriteLine(
                    "====================================");

                MostrarMensaje(
                    string.IsNullOrWhiteSpace(_viewModel.MensajeError)
                        ? "No fue posible consultar el crédito del cliente."
                        : _viewModel.MensajeError);

                return;
            }


            // =====================================================
            // CRÉDITO NO AUTORIZADO
            // =====================================================

            if (!resultado.Data.PuedeVenderCredito)
            {
                var motivos =
                    resultado.Data
                        .MotivosBloqueo;


                _viewModel.MensajeError =
                    motivos.Count > 0
                        ? string.Join(
                            " ",
                            motivos
                        )
                        : "El cliente no tiene crédito disponible para esta venta.";


                MostrarMensaje(
                    _viewModel.MensajeError);

                return;
            }


            // =====================================================
            // VALIDAR CLIENTE
            // =====================================================

            var cliente =
                _viewModel
                    .ClientePosSeleccionado;


            if (cliente is null)
            {
                _viewModel.MensajeError =
                    "No existe un cliente seleccionado.";

                MostrarMensaje(
                    "Para vender a crédito, cierra esta ventana y elige un cliente (F9).");

                return;
            }


            // =====================================================
            // ABRIR CONFIRMACIÓN DE CRÉDITO
            // =====================================================

            var ventanaCredito =
                new CreditoVentaWindow(
                    cliente.Nombre,
                    cliente.Codigo,
                    cliente.Rfc,
                    TotalVenta,
                    resultado.Data,
                    _viewModel.TienePagosParciales ? _viewModel.MontoPagadoActual : 0m
                );


            var confirmado =
                await ventanaCredito
                    .ShowDialog<bool>(
                        this
                    );


            // =====================================================
            // CANCELÓ CONFIRMACIÓN
            // =====================================================

            if (!confirmado)
                return;


            // =====================================================
            // CRÉDITO CONFIRMADO
            // =====================================================

            MetodoSeleccionado =
                "CREDITO";


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "VENTA A CRÉDITO CONFIRMADA POR EL CAJERO");

            Console.WriteLine(
                $"CLIENTE: {cliente.Nombre}");

            Console.WriteLine(
                $"TOTAL: ${TotalVenta:N2}");

            Console.WriteLine(
                "====================================");


            // =====================================================
            // REGRESAR A VENTASVIEW
            // =====================================================
            //
            // IMPORTANTE:
            //
            // Aquí todavía NO llamamos directamente a
            // FinalizarVentaCreditoAsync().
            //
            // Cerramos CobroWindow con true y VentasView
            // será quien ejecute la finalización real.
            //
            // Esto también evita dejar ventanas modales
            // abiertas mientras se procesa el ticket.
            // =====================================================

            Close(true);
        }
        catch (Exception ex)
        {
            _viewModel.MensajeError =
                $"No fue posible procesar la venta a crédito: {ex.Message}";

            MostrarMensaje(
                _viewModel.MensajeError);


            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR VENTA A CRÉDITO:");

            Console.WriteLine(
                ex.ToString());

            Console.WriteLine(
                "====================================");
        }
    }


    // =========================================================
    // PAGOS REGISTRADOS: QUITAR UNO CAPTURADO POR ERROR (SQL 254)
    // =========================================================

    private async System.Threading.Tasks.Task CargarPagosAsync()
    {
        var pagos = await _viewModel.ObtenerPagosServidorAsync();

        ListaPagos.Children.Clear();

        var vigentes = pagos?.FindAll(p => p.EsVigente);

        if (vigentes is null || vigentes.Count == 0)
        {
            ListaPagos.IsVisible = false;
            return;
        }

        PanelPagosRegistrados.IsVisible = true;
        TextoPagosRegistrados.Text = "Pagos registrados en esta venta:";

        foreach (var pago in vigentes)
        {
            var fila = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };

            var texto = new TextBlock
            {
                Text = "✓ " + pago.Texto,
                FontSize = 13,
                Foreground = Avalonia.Media.Brush.Parse("#0B1220"),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
                TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis
            };
            fila.Children.Add(texto);

            var quitar = new Button
            {
                Content = "Quitar",
                Padding = new Avalonia.Thickness(12, 4),
                FontSize = 12,
                Foreground = Avalonia.Media.Brush.Parse("#B91C1C"),
                Background = Avalonia.Media.Brush.Parse("#FEF2F2"),
                BorderBrush = Avalonia.Media.Brush.Parse("#FECACA"),
                BorderThickness = new Avalonia.Thickness(1),
                CornerRadius = new Avalonia.CornerRadius(8),
                IsEnabled = pago.SePuedeCancelar,
                Tag = pago
            };
            ToolTip.SetTip(quitar, pago.SePuedeCancelar
                ? "Quitar este pago (se capturó por error)"
                : pago.MotivoNoCancelable);
            quitar.Click += QuitarPago_Click;
            Grid.SetColumn(quitar, 1);
            fila.Children.Add(quitar);

            ListaPagos.Children.Add(fila);
        }

        ListaPagos.IsVisible = true;
    }


    private async void QuitarPago_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: NovaCoreESDM.Models.Ventas.PagoVenta pago } boton)
            return;

        var ventana = new QuitarPagoWindow($"{pago.FormaPago} ${pago.Importe:N2}");

        if (!await ventana.ShowDialog<bool>(this))
            return;

        boton.IsEnabled = false;
        MostrarMensaje("Quitando el pago…", esInformativo: true);

        var error = await _viewModel.QuitarPagoAsync(pago, ventana.Motivo);

        if (error is not null)
        {
            boton.IsEnabled = true;
            MostrarMensaje(error);
            return;
        }

        // El saldo subió: lo que falta es ahora el total a cobrar.
        TotalVenta = _viewModel.SaldoPendiente;
        TextoTotal.Text = $"${TotalVenta:N2}";

        if (_viewModel.TienePagosParciales)
        {
            TextoEtiquetaTotal.Text = "Saldo restante a pagar";
            TextoSubtituloTotal.Text =
                $"Total: ${_viewModel.Total:N2} | Pagado: ${_viewModel.MontoPagadoActual:N2}";
        }
        else
        {
            TextoEtiquetaTotal.Text = "Total a pagar";
            TextoSubtituloTotal.Text = "Ya no hay pagos registrados: cobra el total con el método correcto.";
        }

        PonerMonto(TotalVenta);
        await CargarPagosAsync();

        if (ListaPagos.Children.Count == 0)
            PanelPagosRegistrados.IsVisible = false;

        MostrarMensaje($"Pago de {pago.FormaPago} ${pago.Importe:N2} quitado. Cobra ${TotalVenta:N2} con el método correcto.", esInformativo: true);
    }


    // =========================================================
    // CERRAR
    // =========================================================

    private void Cerrar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        _ = CerrarAsync();
    }


    // =========================================================
    // CERRAR CON PAGOS YA REGISTRADOS
    // =========================================================
    //
    // Ej.: se registró efectivo, el cliente se arrepiente y quiere pagar
    // con tarjeta. Si solo se cerraba, el pago quedaba en el servidor
    // («A medio cobrar») y el ticket no se podía regresar ni cobrar de
    // otra forma. Al cerrar se ofrece quitar esos pagos.
    // =========================================================

    private bool _cerrando;
    private bool _cierreConfirmado;

    private async System.Threading.Tasks.Task CerrarAsync()
    {
        if (_cerrando)
            return;

        _cerrando = true;

        try
        {
            if (_viewModel.MontoPagadoActual <= 0m || _viewModel.VentaFinalizadaCorrectamente)
            {
                _cierreConfirmado = true;
                Close(false);
                return;
            }

            var pagos = await _viewModel.ObtenerPagosServidorAsync();
            var vigentes = pagos?.FindAll(p => p.EsVigente) ?? new System.Collections.Generic.List<NovaCoreESDM.Models.Ventas.PagoVenta>();

            // Sin lista del servidor (versión vieja o sin internet): se cierra como antes.
            if (vigentes.Count == 0)
            {
                _cierreConfirmado = true;
                Close(false);
                return;
            }

            var opcion = await PreguntarCierreConPagosAsync(vigentes);

            if (opcion == 0)
                return;   // Regresar al cobro

            if (opcion == 1)
            {
                foreach (var pago in vigentes)
                {
                    if (!pago.SePuedeCancelar)
                    {
                        MostrarMensaje(
                            $"El pago de {VentasViewModel.NombreMetodoPago(pago.FormaPago)} por ${pago.Importe:N2} no se puede quitar" +
                            (string.IsNullOrWhiteSpace(pago.MotivoNoCancelable) ? "." : $": {pago.MotivoNoCancelable}"));
                        return;
                    }

                    var error = await _viewModel.QuitarPagoAsync(pago, "El cliente cambió de forma de pago (se cerró el cobro)");

                    if (error is not null)
                    {
                        MostrarMensaje(error);
                        return;
                    }
                }
            }

            _cierreConfirmado = true;
            Close(false);
        }
        finally
        {
            _cerrando = false;
        }
    }


    /// <summary>0 = regresar, 1 = quitar pagos y cerrar, 2 = dejar a medio cobrar.</summary>
    private async System.Threading.Tasks.Task<int> PreguntarCierreConPagosAsync(
        System.Collections.Generic.List<NovaCoreESDM.Models.Ventas.PagoVenta> pagos)
    {
        var resultado = 0;
        var total = 0m;
        var lista = new System.Text.StringBuilder();

        foreach (var p in pagos)
        {
            total += p.Importe;
            lista.AppendLine($"• {VentasViewModel.NombreMetodoPago(p.FormaPago)}: ${p.Importe:N2}");
        }

        var ventana = new Window
        {
            Title = "Cerrar el cobro",
            Width = 500,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Avalonia.Media.Brush.Parse("#F4F6F8")
        };

        Button Boton(string texto, string fondo, string letra, int valor)
        {
            var b = new Button
            {
                Content = texto,
                Height = 48,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch,
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
                CornerRadius = new Avalonia.CornerRadius(14),
                Background = Avalonia.Media.Brush.Parse(fondo),
                Foreground = Avalonia.Media.Brush.Parse(letra),
                FontSize = 15,
                FontWeight = Avalonia.Media.FontWeight.Bold
            };
            b.Click += (_, _) => { resultado = valor; ventana.Close(); };
            return b;
        }

        var quitar = Boton("Quitar los pagos y cerrar (para cobrar de otra forma)", "#B91C1C", "#FFFFFF", 1);
        var dejar = Boton("Dejar a medio cobrar", "#FFFFFF", "#334155", 2);
        var regresar = Boton("Regresar al cobro (Esc)", "#FFFFFF", "#334155", 0);

        ventana.Content = new StackPanel
        {
            Margin = new Avalonia.Thickness(24, 20),
            Spacing = 10,
            Children =
            {
                new TextBlock
                {
                    Text = "ESTA VENTA YA TIENE PAGOS REGISTRADOS",
                    Foreground = Avalonia.Media.Brush.Parse("#B45309"),
                    FontSize = 11,
                    FontWeight = Avalonia.Media.FontWeight.Bold,
                    LetterSpacing = 1.4
                },
                new TextBlock
                {
                    Text = $"${total:N2} ya cobrados",
                    Foreground = Avalonia.Media.Brush.Parse("#0F172A"),
                    FontSize = 24,
                    FontWeight = Avalonia.Media.FontWeight.Bold
                },
                new TextBlock
                {
                    Text = lista.ToString().TrimEnd(),
                    Foreground = Avalonia.Media.Brush.Parse("#334155"),
                    FontSize = 13
                },
                new TextBlock
                {
                    Text = "Si el cliente quiere pagar con otro método, quita los pagos: se regresa el saldo completo " +
                           "y puedes cobrar de nuevo. Si lo dejas a medio cobrar, el pago queda registrado.",
                    Foreground = Avalonia.Media.Brush.Parse("#64748B"),
                    FontSize = 12,
                    TextWrapping = Avalonia.Media.TextWrapping.Wrap
                },
                quitar,
                dejar,
                regresar
            }
        };

        ventana.KeyDown += (_, ev) =>
        {
            if (ev.Key == Key.Escape)
            {
                ev.Handled = true;
                resultado = 0;
                ventana.Close();
            }
        };

        ventana.Opened += (_, _) => regresar.Focus();

        await ventana.ShowDialog(this);
        return resultado;
    }


    // La X de la ventana pasa por la misma pregunta.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_cierreConfirmado &&
            _viewModel.MontoPagadoActual > 0m &&
            !_viewModel.VentaFinalizadaCorrectamente &&
            !e.IsProgrammatic)
        {
            e.Cancel = true;
            _ = CerrarAsync();
            return;
        }

        base.OnClosing(e);
    }
}