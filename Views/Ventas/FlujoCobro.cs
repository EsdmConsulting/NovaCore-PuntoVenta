using Avalonia;
using System;
using System.Linq;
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

/// <summary>
/// Flujo de COBRAR de una venta (forma de pago, efectivo, tarjeta, terminal,
/// transferencia, crédito, Mercado Pago, pagos divididos, entrega del
/// ticket y confirmación). Lo usan Nueva venta y «Cobro de tickets» (para
/// cobrar un ticket enviado sin salir de esa pantalla).
/// </summary>
public sealed class FlujoCobro
{
    private readonly VentasViewModel? _viewModel;
    private readonly Func<Window?> _owner;
    private readonly Action? _limpiarBuscadores;
    private readonly Action? _alTerminar;
    private readonly MercadoPagoService _mercadoPagoService = new();


    /// <param name="alTerminar">Al cerrar el cobro (terminado o no): p. ej. dejar listo el escáner.</param>
    public FlujoCobro(
        VentasViewModel viewModel,
        Func<Window?> owner,
        Action? limpiarBuscadores = null,
        Action? alTerminar = null)
    {
        _viewModel = viewModel;
        _owner = owner;
        _limpiarBuscadores = limpiarBuscadores;
        _alTerminar = alTerminar;
    }


    /// <summary>Mientras esta pantalla cobra, el ViewModel le pide a ella el ticket y la confirmación.</summary>
    public void Suscribir()
    {
        if (_viewModel is null)
            return;

        _viewModel.SolicitarEntregaTicket += EntregaTicketAsync;
        _viewModel.SolicitarTelefonoWhatsApp += TelefonoWhatsAppAsync;
        _viewModel.SolicitarConfirmacionVentaFinalizada += ConfirmacionVentaFinalizadaAsync;
        _viewModel.SolicitarFactura += FacturaAsync;
    }


    public void Desuscribir()
    {
        if (_viewModel is null)
            return;

        _viewModel.SolicitarEntregaTicket -= EntregaTicketAsync;
        _viewModel.SolicitarTelefonoWhatsApp -= TelefonoWhatsAppAsync;
        _viewModel.SolicitarConfirmacionVentaFinalizada -= ConfirmacionVentaFinalizadaAsync;
        _viewModel.SolicitarFactura -= FacturaAsync;
    }


    /// <summary>Venta con factura: ventana de timbrado (la venta ya está cobrada).</summary>
    public async Task<NovaCoreESDM.Models.Facturacion.ResultadoFactura?> FacturaAsync(
        int idVenta,
        string folioTicket,
        decimal total)
    {
        var owner = _owner();

        if (owner is null)
            return null;

        var ventana = new NovaCoreESDM.Views.Facturacion.FacturarVentaWindow(idVenta, folioTicket, total);
        await ventana.ShowDialog<bool>(owner);

        return ventana.Resultado;
    }


    public async Task CobrarAsync()
    {
        if (_viewModel is null)
            return;


        _viewModel.CobroEnCurso = true;

        try
        {
            var owner =
                _owner();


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
                await FinalizarVentaProtegidaAsync();
                return;
            }

            // Cobro dividido: qué método se usó en la vuelta anterior y
            // cuánto estaba pagado antes, para anotarlo en la lista.
            string? metodoAnterior = null;
            var pagadoAntes = _viewModel.MontoPagadoActual;

            // 2 tarjetas: la vuelta anterior fue la primera tarjeta.
            var primeraDeDosTarjetas = false;

            // El cajero ya revisó la terminal: no se le pregunta en cada
            // vuelta, pero la marca sigue hasta que el cobro se registre.
            var cobroInciertoRevisado = false;
            _viewModel.SegundaTarjetaPendiente = false;

            while (true)
            {
                if (metodoAnterior is not null &&
                    _viewModel.MontoPagadoActual > pagadoAntes)
                {
                    _viewModel.AgregarPagoRegistrado(
                        VentasViewModel.NombreMetodoPago(metodoAnterior),
                        _viewModel.MontoPagadoActual - pagadoAntes);

                    // Ya se cobró la primera: la ventana avisa que falta la segunda.
                    if (primeraDeDosTarjetas)
                        _viewModel.SegundaTarjetaPendiente = true;
                }

                primeraDeDosTarjetas = false;
                metodoAnterior = null;

                // Un pago anterior quedó sin respuesta confirmada: antes de
                // abrir cualquier cobro se recarga la venta del servidor.
                // Si no se puede verificar, NO se cobra.
                if (!await _viewModel.VerificarPagoSinConfirmarAsync())
                    return;

                // Ticket de otra caja: solo se cobra con internet (se avisa
                // antes de pasar la tarjeta, no después).
                if (_viewModel.IdVentaACobrar > 0 && !ConexionService.EstaEnLinea)
                {
                    _viewModel.MensajeError =
                        "Se perdió la conexión. El ticket de otra caja solo se puede cobrar con internet: espera a que regrese.";
                    return;
                }

                // Los que ya aparecen registrados en la venta dejan de estar en duda.
                await _viewModel.RevisarCobrosInciertosAsync();

                // Un cobro con tarjeta quedó sin confirmar: el cajero revisa
                // la terminal antes de cobrar con cualquier forma de pago.
                if (!cobroInciertoRevisado &&
                    _viewModel.SaldoPendiente > 0 &&
                    _viewModel.ImporteCobroTarjetaIncierto is { } importeIncierto)
                {
                    if (!await DosTarjetasDialogos.ConfirmarCobroInciertoAsync(owner, importeIncierto))
                        return;

                    cobroInciertoRevisado = true;
                }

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

                // El aviso de la segunda tarjeta es solo para esa vuelta.
                _viewModel.SegundaTarjetaPendiente = false;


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
                    // Ya hay un pago con tarjeta en esta venta: se confirma
                    // que es OTRA tarjeta antes de cobrar (no pasar la misma).
                    if (_viewModel.TienePagoConTarjeta &&
                        !await DosTarjetasDialogos.ConfirmarSegundaAsync(
                            owner,
                            saldoACobrar,
                            _viewModel.TarjetasCobradasVenta))
                        continue;

                    primeraDeDosTarjetas = ventana.DosTarjetas;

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
                            terminalesCaja,
                            _viewModel.TarjetasCobradasVenta
                                .Select(t => t.UltimosDigitos)
                                .Where(d => d.Length == 4)
                                .ToList(),
                            _viewModel.NombreClienteVenta());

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
                            pagoTarjeta.Terminal,
                            pagoTarjeta.NombreCliente);

                    if (!pagoRegistrado)
                        return;

                    if (_viewModel.SaldoPendiente <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                        return;

                    // Queda saldo (pago mixto): se sigue cobrando.
                    continue;
                }


                // =====================================================
                // SALDO DEL CLIENTE (monedero)
                // =====================================================

                if (ventana.MetodoSeleccionado == "SALDO")
                {
                    if (_viewModel.EsVentaSinConexion || !ConexionService.EstaEnLinea)
                    {
                        _viewModel.MensajeError = "Para pagar con saldo se necesita internet.";
                        return;
                    }

                    // Llega escrito el cliente de la venta o el que trae el ticket.
                    var envio = _viewModel.EnvioActual;
                    var sugerido =
                        _viewModel.ClientePosSeleccionado?.Nombre
                        ?? (!string.IsNullOrWhiteSpace(envio?.Cliente) ? envio!.Cliente : envio?.Alias);

                    var pagoSaldo = new PagoSaldoWindow(saldoACobrar, sugerido);

                    // Regresó: vuelve al selector de método de pago.
                    if (!await pagoSaldo.ShowDialog<bool>(owner) || pagoSaldo.Cliente is null)
                        continue;

                    var pagoRegistrado =
                        await _viewModel.RegistrarPagoSaldoAsync(
                            pagoSaldo.Importe,
                            pagoSaldo.Cliente.Id,
                            pagoSaldo.Cliente.Nombre);

                    if (!pagoRegistrado)
                        return;

                    if (_viewModel.SaldoPendiente <= 0 || _viewModel.VentaFinalizadaCorrectamente)
                        return;

                    // Queda por cobrar (pago mixto): se sigue cobrando.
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
                            saldoACobrar,
                            _viewModel.SaldoPendiente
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

                // Depósito bancario: mismo flujo (cuenta y nombre), se
                // registra como transferencia tipo DEPOSITO.
                if (
                    ventana.MetodoSeleccionado is
                    "TRANSFERENCIA" or "DEPOSITO"
                )
                {
                    var esDeposito =
                        ventana.MetodoSeleccionado == "DEPOSITO";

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
                            saldoACobrar,
                            _viewModel.NombreClienteVenta(),
                            esDeposito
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
                                saldoACobrar,
                                pagoTransferencia.CuentaElegida,
                                pagoTransferencia.NombreCliente,
                                esDeposito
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


                    // =================================================
                    // MERCADO PAGO NO ADMITE PAGO DIVIDIDO
                    // =================================================
                    //
                    // El servidor (crear_orden.php) ignora el monto y
                    // siempre cobra el saldo completo de la venta. Si el
                    // cajero eligió un monto menor (pago dividido o
                    // «2 tarjetas»), NO se abre Mercado Pago: se cobraría
                    // de más.
                    // =================================================

                    var saldoVentaMercadoPago =
                        _viewModel.SaldoPendiente;

                    if (saldoACobrar < saldoVentaMercadoPago - 0.005m)
                    {
                        var mensajeDividido =
                            $"Mercado Pago cobra el saldo completo de la venta (${saldoVentaMercadoPago:N2}). " +
                            "Para pago dividido usa otra forma de pago.";

                        _viewModel.MensajeError =
                            mensajeDividido;

                        await new NovaCoreESDM.Views.Comun.AvisoWindow(
                                "Mercado Pago",
                                mensajeDividido)
                            .ShowDialog(owner);

                        continue;
                    }

                    // Lo que se muestra es lo que realmente cobrará.
                    saldoACobrar =
                        saldoVentaMercadoPago;


                    // Antes de abrir el cobro no existe ninguna orden: un error
                    // ahí no deja ningún pago en duda.
                    var cobroAbierto = false;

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


                        // Se anota ANTES de cobrar, igual que con las terminales del
                        // banco: si se apaga el equipo, la venta sigue avisando.
                        var mpYaEnDuda = _viewModel.HayCobroMercadoPagoIncierto;

                        await _viewModel.MarcarCobroMercadoPagoAsync(saldoACobrar);

                        cobroAbierto = true;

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

                            _viewModel.MarcarPagoSinConfirmar();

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

                            _viewModel.MarcarPagoSinConfirmar();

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
                             *
                             * Si la recarga falla, la marca se queda puesta y
                             * no se cobra otra vez con el saldo viejo.
                             */

                            _viewModel.QuitarCobroMercadoPagoIncierto();
                            _viewModel.MarcarPagoSinConfirmar();

                            await _viewModel
                                .CargarVentaActualAsync();

                            if (
                                resultadoMercadoPago.PagoCompleto
                                ||
                                _viewModel.SaldoPendiente <= 0
                            )
                            {
                                var finalizada =
                                    await FinalizarVentaProtegidaAsync();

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

                            _viewModel.QuitarCobroMercadoPagoIncierto();

                            _viewModel.MensajeError =
                                resultadoMercadoPago.Mensaje;

                            continue;
                        }


                        // =================================================
                        // 8b. TERMINAL OCUPADA (NO SE CREÓ NINGÚN COBRO)
                        // =================================================

                        if (resultadoMercadoPago.Estado == "TERMINAL_OCUPADA")
                        {
                            if (!mpYaEnDuda)
                                _viewModel.QuitarCobroMercadoPagoIncierto();

                            _viewModel.MensajeError =
                                resultadoMercadoPago.Mensaje
                                ?? "La terminal Mercado Pago está ocupada.";

                            continue;
                        }


                        // =================================================
                        // 9. ESTADO NO CONCLUYENTE
                        // =================================================

                        _viewModel.MarcarPagoSinConfirmar();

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

                        if (!cobroAbierto)
                            continue;

                        _viewModel.MarcarPagoSinConfirmar();

                        return;
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine("====================================");
                        Console.WriteLine("ERROR GENERAL MERCADO PAGO");
                        Console.WriteLine(ex.ToString());
                        Console.WriteLine("====================================");
                        
                        _viewModel.MensajeError =
                            $"No fue posible procesar el pago con Mercado Pago: {ex.Message}";

                        if (!cobroAbierto)
                            continue;

                        // Pudo fallar después de cobrar: primero se relee la venta
                        // y el cobro sigue anotado como dudoso.
                        _viewModel.MarcarPagoSinConfirmar();

                        return;
                    }
                }
                
            }
        }
        catch (Exception ex)
        {
            // Error inesperado (este flujo viene de un async void: si la
            // excepción sube, cierra el punto de venta). Nunca se relanza.
            Console.WriteLine("====================================");
            Console.WriteLine("ERROR INESPERADO EN EL COBRO");
            Console.WriteLine(ex.ToString());
            Console.WriteLine("====================================");

            NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar(
                $"error en cobro (venta {_viewModel.IdVentaActual}): {ex.GetType().Name}: {ex.Message}");

            _viewModel.MensajeError =
                "Ocurrió un error inesperado durante el cobro. " +
                "Revisa la venta (pagos registrados y saldo) antes de volver a cobrar. " +
                $"Detalle: {ex.Message}";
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

            _alTerminar?.Invoke();
        }
    }


    // =========================================================
    // FINALIZAR CON LA VENTA "OCUPADA"
    // =========================================================
    //
    // Mientras se termina la venta no se deben agregar productos ni
    // tocar el carrito (AgregarPresentacionAlCarritoAsync revisa
    // EstaProcesandoVenta). Se restaura el valor anterior al salir.
    // =========================================================

    private async Task<bool> FinalizarVentaProtegidaAsync()
    {
        var anterior =
            _viewModel!.EstaProcesandoVenta;

        _viewModel.EstaProcesandoVenta =
            true;

        try
        {
            return await _viewModel.FinalizarVentaAsync();
        }
        finally
        {
            _viewModel.EstaProcesandoVenta =
                anterior;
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
                _viewModel.ClaveVentaTerminal,
                _viewModel.FolioVentaActual,
                terminales,
                _viewModel.NombreClienteVenta()
            );


        // Se anota ANTES de cobrar: si se apaga el equipo con el cobro en la
        // terminal, al volver la venta sigue avisando. Solo se quita si la
        // terminal contesta que no cobró o cuando el pago queda registrado.
        // En la misma ventana se puede intentar en varias terminales.
        var enDuda = new System.Collections.Generic.List<NovaCoreESDM.Services.Offline.CobroIncierto>();

        ventana.AlIntentarCobro = terminal =>
        {
            var cobro = _viewModel.MarcarCobroTarjetaIncierto(saldoACobrar, terminal.Id);

            enDuda.Remove(cobro);
            enDuda.Add(cobro);
        };

        ventana.AlNoCobrar = () =>
        {
            if (enDuda.Count == 0)
                return;

            _viewModel.QuitarCobroTarjetaIncierto(enDuda[^1]);
            enDuda.RemoveAt(enDuda.Count - 1);
        };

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


        if (!confirmado || resultado is null || !resultado.Aprobado)
        {
            // Volvió atrás, rechazo o cancelación: la venta sigue igual.
            if (enDuda.Count == 0)
                return true;

            // Se mandó el cobro y la terminal no aclaró si lo hizo.
            _viewModel.MensajeError =
                $"No se sabe si la terminal cobró ${enDuda[^1].Importe:N2}. Revísala antes de cobrar de otra forma; " +
                "si no cobró, vuelve a presionar Cobrar.";

            return false;
        }

        if (resultado.EsDirecto)
            resultado.IdCobroIncierto = enDuda.LastOrDefault()?.Id;


        // Si el cajero no lo escribió, se usa el titular que dio el banco.
        resultado.NombreCliente =
            !string.IsNullOrWhiteSpace(ventana.NombreCliente)
                ? ventana.NombreCliente
                : resultado.Detalle?.Tarjetahabiente;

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

    public async Task<string?> EntregaTicketAsync(
        TicketVenta ticket)
    {
        var owner =
            _owner();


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

    public async Task<string?> TelefonoWhatsAppAsync()
    {
        var owner =
            _owner();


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

    public async Task ConfirmacionVentaFinalizadaAsync(
        string folioTicket)
    {

        if (_viewModel is not null)
        {
            _viewModel.TextoBusqueda = string.Empty;

            // La venta ya se cerró: el cliente se limpia solo en la caja.
            _viewModel.ReiniciarClienteTrasVenta();
        }

        _limpiarBuscadores?.Invoke();

        var owner =
            _owner();

        if (owner is null)
            return;

        var ventana =
            new VentaFinalizadaWindow(
                folioTicket,
                _viewModel?.RecibidoVentaFinalizada ?? 0m,
                _viewModel?.CambioVentaFinalizada ?? 0m
            );

        await ventana
            .ShowDialog(
                owner
            );
    }


}
