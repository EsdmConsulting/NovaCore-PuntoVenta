using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Avalonia.Platform;
using NovaCoreESDM.Models.Configuration;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Services.Configuration;
using SkiaSharp;

namespace NovaCoreESDM.Services.Printing;

public class TicketVentaService
{
    private readonly WindowsRawPrinterService
        _printerService = new();

    private readonly TicketFormatConfigurationService
        _formatoService = new();


    // =========================================================
    // IMPRIMIR UN TICKET (venta nueva o reimpresión)
    // =========================================================

    public async Task<bool> ImprimirAsync(
        TicketVenta ticket)
    {
        var formato =
            _formatoService.Obtener();

        var contenido =
            ConstruirTicket(ticket, formato);

        var nombreDocumento =
            ticket.EsReimpresion
                ? $"Reimpresion {ticket.FolioTicket}"
                : $"Ticket {ticket.FolioTicket}";

        return await _printerService
            .ImprimirAsync(
                contenido,
                nombreDocumento
            );
    }


    // =========================================================
    // VARIAS COPIAS EN UN SOLO TRABAJO DE IMPRESIÓN
    // =========================================================
    //
    // Cada copia lleva su corte. El pagaré del banco (cobro directo
    // con el lector) sale una sola vez, después de la primera copia.
    // Un solo trabajo evita que la impresora pierda copias cuando se
    // mandan muy seguidas.

    public async Task<bool> ImprimirCopiasAsync(TicketVenta ticket, int copias)
    {
        copias = Math.Clamp(copias, 1, 10);

        var formato = _formatoService.Obtener();
        var contenido = new List<byte>();

        for (var i = 0; i < copias; i++)
            contenido.AddRange(ConstruirTicket(ticket, formato, incluirPagare: i == 0));

        return await _printerService.ImprimirAsync(
            contenido.ToArray(),
            copias == 1 ? $"Ticket {ticket.FolioTicket}" : $"Ticket {ticket.FolioTicket} ({copias} copias)");
    }


    /// <summary>
    /// Copias según cómo se pagó (pedido de la empresa):
    /// tarjeta 3; transferencia, depósito o crédito 5; efectivo 2.
    /// Pago mixto: las de la forma que pida más.
    /// Lo demás (p. ej. solo saldo del cliente), 2.
    /// </summary>
    public static int CopiasSegunFormaPago(TicketVenta ticket)
    {
        var esCredito =
            (ticket.FormaPago ?? string.Empty).Contains("dito", StringComparison.OrdinalIgnoreCase) &&
            (ticket.FormaPago ?? string.Empty).StartsWith("Cr", StringComparison.OrdinalIgnoreCase);

        if (esCredito || ticket.Transferencia > 0)
            return 5;

        if (ticket.Tarjeta > 0)
            return 3;

        return 2;
    }


    // =========================================================
    // TICKET DE MUESTRA (para probar el formato sin hacer una venta)
    // =========================================================

    public Task<bool> ImprimirMuestraAsync() =>
        ImprimirAsync(TicketVenta.CrearMuestra());


    // =========================================================
    // PRE-CORTE PROVISIONAL (corte hecho sin internet)
    // =========================================================

    public sealed class DatosPreCorte
    {
        public string Caja { get; set; } = string.Empty;
        public string Cajero { get; set; } = string.Empty;
        public int IdTurno { get; set; }
        public DateTime Fecha { get; set; } = DateTime.Now;
        public decimal EfectivoContado { get; set; }
        public string Observaciones { get; set; } = string.Empty;
        public int VentasSinConexion { get; set; }
        public int VentasCanceladas { get; set; }
        public decimal Efectivo { get; set; }
        public decimal Tarjeta { get; set; }
        public decimal Credito { get; set; }
        public int Abonos { get; set; }
        public decimal AbonosTotal { get; set; }
    }


    /// <summary>
    /// Comprobante del corte hecho sin internet. No es el corte oficial: el
    /// servidor lo cierra (y calcula esperado y diferencia) al volver la conexión.
    /// </summary>
    public async Task<bool> ImprimirPreCorteAsync(DatosPreCorte d)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        AgregarTexto(bytes, "\nPRE-CORTE (SIN CONEXION)\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, "Provisional - no es el corte oficial\n\n");

        Izquierda(bytes);
        AgregarTexto(bytes, AlinearDosColumnas("Caja:", d.Caja, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Cajero:", d.Cajero, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Turno:", d.IdTurno.ToString(), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", d.Fecha.ToString("dd/MM/yyyy HH:mm"), ancho));
        SeparadorDoble(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("EFECTIVO CONTADO:", $"${d.EfectivoContado:N2}", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);

        AgregarTexto(bytes, "Operaciones sin conexion del turno\n");
        AgregarTexto(bytes, AlinearDosColumnas("Ventas:", d.VentasSinConexion.ToString(), ancho));
        if (d.VentasCanceladas > 0)
            AgregarTexto(bytes, AlinearDosColumnas("Canceladas:", d.VentasCanceladas.ToString(), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Efectivo:", $"${d.Efectivo:N2}", ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Tarjeta:", $"${d.Tarjeta:N2}", ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Credito:", $"${d.Credito:N2}", ancho));
        AgregarTexto(bytes, AlinearDosColumnas($"Abonos ({d.Abonos}):", $"${d.AbonosTotal:N2}", ancho));
        Separador(bytes, ancho);

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
            AgregarTexto(bytes, $"Obs: {d.Observaciones}\n");

        AgregarTexto(bytes,
            "\nEl corte oficial (efectivo esperado y\ndiferencia) se cierra en el servidor\n" +
            "cuando regrese el internet. Se puede\nreimprimir desde Cortes.\n");

        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        Centrar(bytes);
        AgregarTexto(bytes, "Firma del cajero\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Pre-corte turno {d.IdTurno}");
    }


    // =========================================================
    // PASE A CAJA (caja que solo vende)
    // =========================================================

    public sealed class DatosPase
    {
        public string NumeroPase { get; set; } = string.Empty;
        public string CodigoPase { get; set; } = string.Empty;
        public string CajaDestino { get; set; } = string.Empty;
        public string CajaOrigen { get; set; } = string.Empty;
        public string Vendedor { get; set; } = string.Empty;
        public string Cliente { get; set; } = string.Empty;
        public bool RequiereFactura { get; set; }
        public string Alias { get; set; } = string.Empty;
        public string LugarEntrega { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public DateTime Fecha { get; set; } = DateTime.Now;
        public List<TicketVentaDetalle> Productos { get; set; } = new();

        /// <summary>Lo imprime sola la caja que cobra al recibir el envío (F6).</summary>
        public bool CopiaCaja { get; set; }

        /// <summary>Artículos del ticket (la copia de caja no trae el detalle).</summary>
        public int NumeroArticulos { get; set; }
    }


    /// <summary>
    /// Lo que se lleva el cliente para pagar en otra caja: número grande,
    /// caja donde paga, total y código de barras (se escanea en la caja que
    /// cobra). No es un ticket de venta.
    /// </summary>
    public async Task<bool> ImprimirPaseAsync(DatosPase d)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);

        if (d.CopiaCaja)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "\nTICKET DE PRE-VENTA\n");
            Negrita(bytes, false);
            AgregarTexto(bytes, "PASE A CAJA A REALIZAR SU PAGO\n");
        }
        else
            AgregarTexto(bytes, "\nPASE A CAJA\n");
        AgregarTexto(bytes, (d.RequiereFactura ? "[FACTURA]" : "[MOSTRADOR]") + "\n");

        // Número del pase en tamaño 3x.
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x22 });
        Negrita(bytes, true);
        AgregarTexto(bytes, $"{d.NumeroPase}\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });

        // Caja donde paga y total, en doble tamaño.
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        AgregarTexto(bytes, $"PAGUE EN {d.CajaDestino}\n");
        AgregarTexto(bytes, $"${d.Total:N2}\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });

        // Código de barras CODE128 con el texto abajo.
        if (!string.IsNullOrWhiteSpace(d.CodigoPase))
        {
            var datos = System.Text.Encoding.ASCII.GetBytes("{B" + d.CodigoPase.Trim().ToUpperInvariant());

            AgregarTexto(bytes, "\n");
            bytes.AddRange(new byte[] { 0x1D, 0x68, 80 });   // alto
            bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });    // ancho del módulo
            bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });    // texto debajo
            bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)datos.Length });
            bytes.AddRange(datos);
            AgregarTexto(bytes, "\n");
        }

        Izquierda(bytes);
        Separador(bytes, ancho);
        AgregarTexto(bytes, AlinearDosColumnas(d.CopiaCaja ? "Enviado:" : "Fecha:", d.Fecha.ToString("dd/MM/yyyy HH:mm"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas(d.CopiaCaja ? "Terminal:" : "Vendio:", $"{d.CajaOrigen}", ancho));
        if (!string.IsNullOrWhiteSpace(d.Vendedor))
            AgregarTexto(bytes, AlinearDosColumnas(d.CopiaCaja ? "Capturo:" : "Atendio:", d.Vendedor, ancho));
        if (!string.IsNullOrWhiteSpace(d.Cliente))
            AgregarTexto(bytes, AlinearDosColumnas("Cliente:", d.Cliente, ancho));
        if (!string.IsNullOrWhiteSpace(d.Alias) && d.Alias != d.Cliente)
            AgregarTexto(bytes, AlinearDosColumnas("Alias:", d.Alias, ancho));
        if (!string.IsNullOrWhiteSpace(d.LugarEntrega))
            AgregarTexto(bytes, AlinearDosColumnas("Entrega:", d.LugarEntrega, ancho));
        Separador(bytes, ancho);

        // Productos como en el ticket de venta: clave y nombre, y debajo
        // «1 KG X $165.00=   $165.00».
        foreach (var producto in d.Productos)
        {
            var nombre = string.IsNullOrWhiteSpace(producto.Codigo)
                ? producto.Producto
                : $"{producto.Codigo.Trim()} {producto.Producto}";

            AgregarLineaProducto(
                bytes,
                nombre,
                producto.Presentacion,
                producto.Cantidad,
                producto.PrecioUnitario,
                producto.Importe,
                ancho,
                negativo: false,
                unidad: producto.UnidadMedida);
        }

        if (d.Productos.Count > 0)
        {
            var articulos = d.Productos.Sum(p => p.Cantidad);
            Separador(bytes, ancho);
            AgregarTexto(bytes, AlinearDosColumnas("Articulos:",
                articulos == decimal.Truncate(articulos)
                    ? articulos.ToString("0", CultureInfo.InvariantCulture)
                    : articulos.ToString("0.###", CultureInfo.InvariantCulture), ancho));
        }
        else if (d.NumeroArticulos > 0)
            AgregarTexto(bytes, AlinearDosColumnas("Articulos:", d.NumeroArticulos.ToString(), ancho));

        SeparadorDoble(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("TOTAL A PAGAR:", $"${d.Total:N2}", ancho));
        Negrita(bytes, false);

        Centrar(bytes);
        AgregarTexto(bytes, d.CopiaCaja
            ? "\nDocumento informativo sin validez fiscal.\nSujeto a disponibilidad hasta su pago\nen caja.\n"
            : "\nEste pase NO es comprobante de pago.\nPresentelo en la caja indicada.\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Pase {d.NumeroPase}");
    }


    // =========================================================
    // PEDIDO POR ANTICIPADO (F7): ORDEN DE SURTIDO, SIN PAGAR
    // =========================================================

    public sealed class DatosPedidoAnticipado
    {
        public string NumeroPedido { get; set; } = string.Empty;
        public string CodigoPase { get; set; } = string.Empty;
        public string ClienteReferencia { get; set; } = string.Empty;
        public string Telefono { get; set; } = string.Empty;
        public string Nota { get; set; } = string.Empty;
        public string Capturista { get; set; } = string.Empty;
        public string Terminal { get; set; } = string.Empty;
        public decimal Total { get; set; }
        public DateTime Fecha { get; set; } = DateTime.Now;
        public List<TicketVentaDetalle> Productos { get; set; } = new();
    }


    /// <summary>
    /// Especificación Luis Fer (req. 2 y 3): encabezado «PEDIDO POR ANTICIPADO —
    /// SOLO PARA SURTIDO», productos con casilla, y al pie «SURTIR MERCANCÍA —
    /// PENDIENTE DE COBRO», cliente/referencia, hora, capturista, código de
    /// barras para cobro y líneas Surtido por / Verificado por.
    /// </summary>
    public async Task<bool> ImprimirPedidoAnticipadoAsync(DatosPedidoAnticipado d) =>
        await _printerService.ImprimirAsync(ConstruirPedidoAnticipado(d), $"Pedido {d.NumeroPedido}");


    public byte[] ConstruirPedidoAnticipado(DatosPedidoAnticipado d)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        AgregarTexto(bytes, "\n*** PEDIDO POR ANTICIPADO ***\n*** SOLO PARA SURTIDO ***\n");
        Negrita(bytes, false);

        AgregarTexto(bytes, "ORDEN DE SURTIDO ANTICIPADO\n(NO PAGADO)\n");

        // Número del pedido en tamaño 3x.
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x22 });
        Negrita(bytes, true);
        AgregarTexto(bytes, $"{d.NumeroPedido}\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });

        Izquierda(bytes);
        Separador(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("CANT.", "SURTIDO", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);

        foreach (var producto in d.Productos)
        {
            var cantidad = producto.Cantidad == decimal.Truncate(producto.Cantidad)
                ? producto.Cantidad.ToString("0", CultureInfo.InvariantCulture)
                : producto.Cantidad.ToString("0.000", CultureInfo.InvariantCulture);

            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas($"{cantidad} {producto.Presentacion}".Trim(), "[  ]", ancho));
            Negrita(bytes, false);
            AgregarTexto(bytes, producto.Producto + "\n");
        }

        Separador(bytes, ancho);
        AgregarTexto(bytes, AlinearDosColumnas("Renglones:", d.Productos.Count.ToString(), ancho));
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("TOTAL A PAGAR:", $"${d.Total:N2}", ancho));
        Negrita(bytes, false);

        // ---- Pie dinámico del pedido anticipado
        SeparadorDoble(bytes, ancho);
        Centrar(bytes);
        Negrita(bytes, true);
        AgregarTexto(bytes, "SURTIR MERCANCIA\nPENDIENTE DE COBRO\n");
        Negrita(bytes, false);

        Izquierda(bytes);
        AgregarTexto(bytes, AlinearDosColumnas("Cliente / Ref:", d.ClienteReferencia, ancho));
        if (!string.IsNullOrWhiteSpace(d.Telefono))
            AgregarTexto(bytes, AlinearDosColumnas("Telefono:", d.Telefono, ancho));
        if (!string.IsNullOrWhiteSpace(d.Nota))
            AgregarTexto(bytes, $"Nota: {d.Nota}\n");
        AgregarTexto(bytes, AlinearDosColumnas("Capturo:", string.IsNullOrWhiteSpace(d.Terminal) ? d.Capturista : $"{d.Capturista} ({d.Terminal})", ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Hora de captura:", d.Fecha.ToString("dd/MM/yyyy HH:mm"), ancho));

        AgregarTexto(bytes, "\n\nSurtido por: ____________________\n");
        AgregarTexto(bytes, "\n\nVerificado por: _________________\n");

        Centrar(bytes);
        if (!string.IsNullOrWhiteSpace(d.CodigoPase))
        {
            var datos = Encoding.ASCII.GetBytes("{B" + d.CodigoPase.Trim().ToUpperInvariant());

            AgregarTexto(bytes, "\n");
            bytes.AddRange(new byte[] { 0x1D, 0x68, 80 });
            bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
            bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
            bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)datos.Length });
            bytes.AddRange(datos);
            AgregarTexto(bytes, "\n");
        }

        AgregarTexto(bytes, $"Folio: PEDIDO {d.NumeroPedido}\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, "PRESENTAR ESTE TICKET EN CAJA\nPARA COBRO\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, "Documento informativo sin validez fiscal.\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // COMPROBANTE DE ABONO A CRÉDITO (original cliente + copia caja)
    // =========================================================

    /// <summary>
    /// Tantos del comprobante de abono según cómo pagó (pedido de Luis Fer):
    /// efectivo 5, transferencia 7; las demás formas, 2 (original y copia).
    /// </summary>
    public static int CopiasAbono(string? formaPagoSat) => formaPagoSat?.Trim() switch
    {
        "01" => 5,
        "03" => 7,
        _ => 2
    };


    /// <summary>Imprime todos los tantos en un solo trabajo (cada uno con su corte).</summary>
    public async Task<bool> ImprimirAbonoAsync(NovaCoreESDM.Models.Abonos.AbonoRegistrado a, bool esReimpresion = false)
    {
        var copias = CopiasAbono(a.FormaPagoSat);
        var bytes = new List<byte>();
        bytes.AddRange(ConstruirAbono(a, "ORIGINAL - CLIENTE", esReimpresion));

        if (copias == 2)
            bytes.AddRange(ConstruirAbono(a, "COPIA - CAJA / CREDITO", esReimpresion));
        else
            for (var i = 2; i <= copias; i++)
                bytes.AddRange(ConstruirAbono(a, $"COPIA {i} DE {copias} - CAJA / CREDITO", esReimpresion));

        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Abono {a.TextoFolio}");
    }


    public byte[] ConstruirAbono(NovaCoreESDM.Models.Abonos.AbonoRegistrado a, string tanto, bool esReimpresion = false)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        if (esReimpresion)
            LeyendaCopia(bytes);

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, "COMPROBANTE DE CREDITO\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        Negrita(bytes, true);
        AgregarTexto(bytes, a.EsPendienteValidacion ? "RECIBO PROVISIONAL\n" : "ABONO A CREDITO\n");
        AgregarTexto(bytes, a.TextoFolio + "\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        AgregarTexto(bytes, tanto + "\n");

        if (a.EsPendienteValidacion)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "PENDIENTE DE VALIDACION BANCARIA\n");
            Negrita(bytes, false);
            AgregarTexto(bytes, "El saldo se actualiza cuando Credito\nconfirme el deposito.\n");
        }

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);

        var fecha = DateTime.TryParse(a.Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : DateTime.Now;
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", fecha.ToString("dd/MM/yyyy HH:mm:ss"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Caja:", a.Caja ?? string.Empty, ancho));
        if (!string.IsNullOrWhiteSpace(a.Cajero))
            AgregarTexto(bytes, AlinearDosColumnas("Cajero:", a.Cajero, ancho));
        Separador(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, (a.Cliente?.Nombre ?? string.Empty) + "\n");
        Negrita(bytes, false);
        if (!string.IsNullOrWhiteSpace(a.Cliente?.Rfc))
            AgregarTexto(bytes, $"RFC: {a.Cliente!.Rfc}\n");
        SeparadorDoble(bytes, ancho);

        AgregarTexto(bytes, AlinearDosColumnas("Saldo anterior:", $"${a.SaldoAnterior:N2}", ancho));
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("ABONO:", $"${a.Monto:N2}", ancho));
        Negrita(bytes, false);
        AgregarTexto(bytes, AlinearDosColumnas("Forma de pago:", a.FormaPagoTexto ?? a.FormaPagoSat ?? string.Empty, ancho));
        if (!string.IsNullOrWhiteSpace(a.Referencia))
            AgregarTexto(bytes, AlinearDosColumnas("Referencia:", a.Referencia, ancho));

        Separador(bytes, ancho);
        Negrita(bytes, true);
        if (a.EsPendienteValidacion)
        {
            AgregarTexto(bytes, AlinearDosColumnas("SALDO ACTUAL:", $"${a.SaldoNuevo:N2}", ancho));
            Negrita(bytes, false);
            if (a.SaldoPrevisto is { } previsto)
                AgregarTexto(bytes, AlinearDosColumnas("Al validarse quedara:", $"${previsto:N2}", ancho));
        }
        else
        {
            AgregarTexto(bytes, AlinearDosColumnas("NUEVO SALDO:", $"${a.SaldoNuevo:N2}", ancho));
            Negrita(bytes, false);
        }
        if (a.DisponibleNuevo is { } disponible)
            AgregarTexto(bytes, AlinearDosColumnas("Credito disponible:", $"${disponible:N2}", ancho));
        if (a.CreditoLiberado)
            AgregarTexto(bytes, "Linea de credito liberada.\n");

        // Abono mayor a la deuda: lo que fue a la deuda y lo que queda a favor.
        if (a.GeneraSaldoFavor)
        {
            Separador(bytes, ancho);
            if (a.AplicadoDeuda > 0)
                AgregarTexto(bytes, AlinearDosColumnas("Aplicado a la deuda:", $"${a.AplicadoDeuda:N2}", ancho));
            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas("A SALDO A FAVOR:", $"${a.MontoSaldoFavor:N2}", ancho));
            Negrita(bytes, false);
            if (a.EsPendienteValidacion)
            {
                AgregarTexto(bytes, "El saldo a favor AUN NO SE ACREDITA:\nse acredita cuando Credito valide\nel deposito.\n");
                if (a.SaldoFavorAnterior is { } favorActual)
                    AgregarTexto(bytes, AlinearDosColumnas("Saldo a favor actual:", $"${favorActual:N2}", ancho));
            }
            else if (a.SaldoFavorNuevo is { } favorNuevo)
            {
                AgregarTexto(bytes, AlinearDosColumnas("Saldo a favor total:", $"${favorNuevo:N2}", ancho));
            }
        }

        if (a.Documentos.Count > 0)
        {
            SeparadorDoble(bytes, ancho);
            AgregarTexto(bytes, a.EsPendienteValidacion ? "Se aplicara a:\n" : "Notas / facturas abonadas:\n");
            Separador(bytes, ancho);

            foreach (var d in a.Documentos)
            {
                AgregarTexto(bytes, AlinearDosColumnas(d.Folio, $"${d.MontoAplicado:N2}", ancho));
                AgregarTexto(bytes, AlinearDosColumnas(
                    d.Liquidado ? "  LIQUIDADO" : "  Saldo parcial",
                    d.Liquidado ? "$0.00" : $"${d.SaldoRestante:N2}",
                    ancho));
            }
        }

        if (!string.IsNullOrWhiteSpace(a.Observaciones))
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, $"Obs: {a.Observaciones}\n");
        }

        if (a.RequiereFactura)
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, "REQUIERE FACTURA: SI\n");
            AgregarTexto(bytes, $"{NovaCoreESDM.ViewModels.Abonos.AbonoMensajes.EntregaFactura}\n");
        }

        // Complemento de pago timbrado: UUID y QR del SAT.
        if (a.Rep is { Timbrado: true } rep)
        {
            SeparadorDoble(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, "COMPLEMENTO DE PAGO CFDI 4.0\n");
            Negrita(bytes, false);
            if (!string.IsNullOrWhiteSpace(rep.SerieFolio))
                AgregarTexto(bytes, $"Folio: {rep.SerieFolio}\n");
            AgregarTexto(bytes, $"UUID:\n{PartirCodigo(rep.Uuid, ancho)}\n");

            if (!string.IsNullOrWhiteSpace(rep.UrlVerificacion))
            {
                Centrar(bytes);
                AgregarQr(bytes, rep.UrlVerificacion);
                Izquierda(bytes);
            }
        }
        else if (a.Rep is { NoAplica: false })
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, "Complemento de pago (REP) en tramite.\n");
        }

        // Código de barras de auditoría.
        Centrar(bytes);
        var codigo = System.Text.Encoding.ASCII.GetBytes("{B" + a.TextoFolio);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x68, 60 });
        bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)codigo.Length });
        bytes.AddRange(codigo);

        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, tanto.StartsWith("ORIGINAL") ? "Firma de quien recibe (caja)\n" : "Firma de conformidad del cliente\n");
        AgregarTexto(bytes, "\nEste comprobante no es una factura.\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // SALDOS DE CLIENTES: DEPÓSITO Y DEVOLUCIÓN (2 tantos)
    // =========================================================

    public async Task<bool> ImprimirDepositoSaldoAsync(NovaCoreESDM.Models.Saldos.DepositoSaldo d, bool esReimpresion = false)
    {
        var bytes = new List<byte>();
        bytes.AddRange(ConstruirDepositoSaldo(d, "ORIGINAL - CLIENTE", esReimpresion));
        bytes.AddRange(ConstruirDepositoSaldo(d, "COPIA - CAJA", esReimpresion));
        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Deposito {d.TextoFolio}");
    }


    public byte[] ConstruirDepositoSaldo(NovaCoreESDM.Models.Saldos.DepositoSaldo d, string tanto, bool esReimpresion = false)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        EncabezadoSaldo(bytes, formato, esReimpresion,
            d.EsPendienteValidacion ? "RECIBO PROVISIONAL" : "DEPOSITO A SALDO", d.TextoFolio, tanto);

        if (d.EsPendienteValidacion)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "PENDIENTE DE VALIDACION\n");
            Negrita(bytes, false);
            AgregarTexto(bytes, "El saldo se podra usar cuando se\nconfirme el deposito.\n");
        }

        Izquierda(bytes);
        DatosSaldo(bytes, ancho, d.Fecha, d.TextoCaja, d.Cajero, d.Cliente?.Nombre, d.Cliente?.Rfc);

        AgregarTexto(bytes, AlinearDosColumnas("Saldo anterior:", $"${d.SaldoAnterior:N2}", ancho));
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("DEPOSITO:", $"${d.Monto:N2}", ancho));
        Negrita(bytes, false);
        AgregarTexto(bytes, AlinearDosColumnas("Forma de pago:", d.TextoFormaPago, ancho));
        if (!string.IsNullOrWhiteSpace(d.Referencia))
            AgregarTexto(bytes, AlinearDosColumnas("Referencia:", d.Referencia, ancho));

        Separador(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("SALDO DISPONIBLE:", $"${d.SaldoNuevo:N2}", ancho));
        Negrita(bytes, false);
        if (d.EsPendienteValidacion)
            AgregarTexto(bytes, AlinearDosColumnas("Al validarse:", $"${d.SaldoNuevo + d.Monto:N2}", ancho));

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, $"Nota: {d.Observaciones}\n");
        }

        PieSaldo(bytes, formato, d.TextoFolio,
            tanto.StartsWith("ORIGINAL") ? "Firma de quien recibe (caja)" : "Firma del cliente",
            "Use su saldo en sus compras: diga\nsu nombre al pagar.");

        return bytes.ToArray();
    }


    // =========================================================
    // COBRO DE COTIZACIÓN / REMISIÓN EN CAJA
    // =========================================================

    public async Task<bool> ImprimirCobroDocumentoAsync(NovaCoreESDM.Models.Documentos.CobroDocumento c, bool esReimpresion = false)
    {
        var bytes = new List<byte>();
        bytes.AddRange(ConstruirCobroDocumento(c, "ORIGINAL - CLIENTE", esReimpresion));
        bytes.AddRange(ConstruirCobroDocumento(c, "COPIA - CAJA", esReimpresion));
        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Cobro {c.TextoFolio}");
    }


    public byte[] ConstruirCobroDocumento(NovaCoreESDM.Models.Documentos.CobroDocumento c, string tanto, bool esReimpresion = false)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        EncabezadoSaldo(bytes, formato, esReimpresion,
            c.EstaCancelado ? "COBRO CANCELADO" : c.EsCredito ? "REMISION A CREDITO" : "COBRO DE REMISION", c.TextoFolio, tanto);

        Izquierda(bytes);
        DatosSaldo(bytes, ancho, c.Fecha, c.TextoCaja, c.Cajero, c.Cliente?.Nombre, c.Cliente?.Rfc);

        Negrita(bytes, true);
        if (!string.IsNullOrWhiteSpace(c.Remision?.Folio))
            AgregarTexto(bytes, AlinearDosColumnas("Remision:", c.Remision!.Folio!, ancho));
        Negrita(bytes, false);
        if (!string.IsNullOrWhiteSpace(c.Cotizacion?.Folio))
            AgregarTexto(bytes, AlinearDosColumnas("Cotizacion:", c.Cotizacion!.Folio!, ancho));

        Separador(bytes, ancho);

        if (c.EsCredito)
        {
            AgregarTexto(bytes, "Queda a credito: se paga en Credito\ny Cobranza.\n");
        }
        else
        {
            foreach (var p in c.Pagos)
            {
                AgregarTexto(bytes, AlinearDosColumnas(p.TextoForma + ":", $"${p.Monto:N2}", ancho));
                var detalle = string.Join(" ", new[]
                {
                    string.IsNullOrWhiteSpace(p.TextoReferencia) ? null : $"Ref. {p.TextoReferencia}",
                    p.Banco
                }.Where(t => !string.IsNullOrWhiteSpace(t)));
                if (detalle.Length > 0)
                    AgregarTexto(bytes, $"  {detalle}\n");
            }
        }

        Separador(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas(c.EsCredito ? "TOTAL A CREDITO:" : "TOTAL COBRADO:", $"${c.Total:N2}", ancho));
        Negrita(bytes, false);

        if (c.EstaCancelado && c.Cancelacion is { } can)
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, $"Cancelado: {can.Motivo}\n");
            if (!string.IsNullOrWhiteSpace(can.Supervisor))
                AgregarTexto(bytes, $"Autorizo: {can.Supervisor}\n");
        }

        PieSaldo(bytes, formato, c.TextoFolio,
            tanto.StartsWith("ORIGINAL") ? "Firma de quien recibe (caja)" : "Firma del cliente",
            "Conserve este comprobante.");

        return bytes.ToArray();
    }


    public async Task<bool> ImprimirDevolucionSaldoAsync(NovaCoreESDM.Models.Saldos.DevolucionSaldo d, bool esReimpresion = false)
    {
        var bytes = new List<byte>();
        bytes.AddRange(ConstruirDevolucionSaldo(d, "ORIGINAL - CLIENTE", esReimpresion));
        bytes.AddRange(ConstruirDevolucionSaldo(d, "COPIA - CAJA", esReimpresion));
        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Devolucion {d.TextoFolio}");
    }


    public byte[] ConstruirDevolucionSaldo(NovaCoreESDM.Models.Saldos.DevolucionSaldo d, string tanto, bool esReimpresion = false)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        EncabezadoSaldo(bytes, formato, esReimpresion, "DEVOLUCION DE SALDO", d.TextoFolio, tanto);

        Izquierda(bytes);
        DatosSaldo(bytes, ancho, d.Fecha, d.TextoCaja, d.Cajero, d.Cliente?.Nombre, d.Cliente?.Rfc);

        AgregarTexto(bytes, AlinearDosColumnas("Saldo anterior:", $"${d.SaldoAnterior:N2}", ancho));
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("ENTREGADO EN EFECTIVO:", $"${d.Monto:N2}", ancho));
        AgregarTexto(bytes, AlinearDosColumnas("SALDO QUE QUEDA:", $"${d.SaldoNuevo:N2}", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);
        if (!string.IsNullOrWhiteSpace(d.Motivo))
            AgregarTexto(bytes, $"Motivo: {d.Motivo}\n");
        if (!string.IsNullOrWhiteSpace(d.Supervisor))
            AgregarTexto(bytes, AlinearDosColumnas("Autorizo:", d.Supervisor, ancho));

        PieSaldo(bytes, formato, d.TextoFolio,
            tanto.StartsWith("ORIGINAL") ? "Firma del cajero que entrega" : "Firma del cliente que recibe",
            null);

        return bytes.ToArray();
    }


    private void EncabezadoSaldo(List<byte> bytes, TicketFormatConfiguration formato, bool esReimpresion, string titulo, string folio, string tanto)
    {
        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        if (esReimpresion)
            LeyendaCopia(bytes);

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, "SALDO DEL CLIENTE\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        Negrita(bytes, true);
        AgregarTexto(bytes, titulo + "\n");
        AgregarTexto(bytes, folio + "\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        AgregarTexto(bytes, tanto + "\n");
    }


    private void DatosSaldo(List<byte> bytes, int ancho, string? fechaTexto, string? caja, string? cajero, string? cliente, string? rfc)
    {
        SeparadorDoble(bytes, ancho);
        var fecha = DateTime.TryParse(fechaTexto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : DateTime.Now;
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", fecha.ToString("dd/MM/yyyy HH:mm:ss"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Caja:", caja ?? string.Empty, ancho));
        if (!string.IsNullOrWhiteSpace(cajero))
            AgregarTexto(bytes, AlinearDosColumnas("Cajero:", cajero, ancho));
        Separador(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, (cliente ?? string.Empty) + "\n");
        Negrita(bytes, false);
        if (!string.IsNullOrWhiteSpace(rfc))
            AgregarTexto(bytes, $"RFC: {rfc}\n");
        SeparadorDoble(bytes, ancho);
    }


    private void PieSaldo(List<byte> bytes, TicketFormatConfiguration formato, string folio, string firma, string? leyenda)
    {
        Centrar(bytes);
        var codigo = System.Text.Encoding.ASCII.GetBytes("{B" + folio);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x68, 60 });
        bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)codigo.Length });
        bytes.AddRange(codigo);

        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, firma + "\n");
        if (!string.IsNullOrWhiteSpace(leyenda))
            AgregarTexto(bytes, "\n" + leyenda + "\n");
        AgregarTexto(bytes, "\nEste comprobante no es una factura.\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });
    }


    // =========================================================
    // TICKET DE CORTE DE CAJA (al cerrar el turno y desde el historial)
    // =========================================================

    public sealed class DatosCorte
    {
        public int IdCorte { get; set; }
        public int IdTurno { get; set; }
        public string Caja { get; set; } = string.Empty;
        public string Cajero { get; set; } = string.Empty;
        public string Apertura { get; set; } = string.Empty;
        public string Cierre { get; set; } = string.Empty;
        public decimal EfectivoEsperado { get; set; }
        public decimal EfectivoContado { get; set; }
        public string? Observaciones { get; set; }
        public bool EsReimpresion { get; set; }
        public NovaCoreESDM.Models.Turno.ResumenTurnoData? Resumen { get; set; }

        /// <summary>Conteo de la cajera: denominación ("1000" … "0.50") → piezas.</summary>
        public Dictionary<string, int>? Desglose { get; set; }
    }


    private const int TantosRetirosCorte = 3;

    public async Task<bool> ImprimirCorteAsync(DatosCorte d)
    {
        string tienda;
        try { tienda = await new NovaCoreESDM.Services.Configuration.TerminalConfigurationService().ObtenerOrigenTicketAsync(); }
        catch { tienda = string.Empty; }

        var folio = d.IdCorte > 0 ? $"CORTE-{d.IdCorte:00000}" : $"TURNO-{d.IdTurno}";
        // Dos tickets: el corte completo y el de retiros con el cierre del efectivo.
        var bytes = new List<byte>();
        bytes.AddRange(ConstruirCorte(d, tienda));
        // Retiros de caja: 3 tantos al cerrar el turno, uno al reimprimir.
        for (var i = 0; i < (d.EsReimpresion ? 1 : TantosRetirosCorte); i++)
            bytes.AddRange(ConstruirCorteRetiros(d, tienda));
        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Corte {folio}");
    }


    public byte[] ConstruirCorte(DatosCorte d, string? tienda = null)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();
        var r = d.Resumen;
        string M(decimal v) => $"${v:N2}";
        void Linea(string etiqueta, string valor) => AgregarTexto(bytes, AlinearDosColumnas(etiqueta, valor, ancho));
        void Titulo(string t)
        {
            Separador(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, t + "\n");
            Negrita(bytes, false);
        }

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        if (formato.MostrarLogo)
        {
            Centrar(bytes);
            AgregarLogo(bytes);
        }

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);
        if (formato.MostrarUnidadOperativa && !string.IsNullOrWhiteSpace(tienda))
            AgregarTexto(bytes, tienda + "\n");

        if (d.EsReimpresion)
            LeyendaCopia(bytes);

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        AgregarTexto(bytes, "CORTE DE CAJA\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        AgregarTexto(bytes, (d.IdCorte > 0 ? $"CORTE-{d.IdCorte:00000}" : $"TURNO {d.IdTurno}") + "\n");
        Negrita(bytes, false);

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        Linea("Caja:", d.Caja);
        Linea("Cajero:", d.Cajero);
        Linea("Turno:", d.IdTurno.ToString());
        if (!string.IsNullOrWhiteSpace(d.Apertura)) Linea("Apertura:", d.Apertura);
        if (!string.IsNullOrWhiteSpace(d.Cierre)) Linea("Cierre:", d.Cierre);
        if (d.EsReimpresion) Linea("Impreso:", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));

        // ---------------- VENTAS ----------------
        if (r?.Ventas is { } v)
        {
            var deposito = Math.Min(Math.Max(v.Depositos, 0m), v.Transferencias);
            Titulo("VENTAS");
            // «(n)» = tickets con esa forma de pago (uno con 2 formas cuenta en las 2).
            string N(int n) => n > 0 ? $" ({n})" : string.Empty;
            Linea("Tickets:", (v.Tickets > 0 ? v.Tickets : v.Cantidad).ToString());
            Linea($"Efectivo{N(v.TicketsEfectivo)}:", M(v.Efectivo));
            if (v.TarjetasCredito is not null || v.TarjetasDebito is not null)
            {
                Linea($"T. credito{N(v.TicketsTarjetasCredito)}:", M(v.TarjetasCredito ?? 0m));
                Linea($"T. debito{N(v.TicketsTarjetasDebito)}:", M(v.TarjetasDebito ?? 0m));
                var otras = v.Tarjetas - (v.TarjetasCredito ?? 0m) - (v.TarjetasDebito ?? 0m);
                if (otras > 0m)
                    Linea("Otras tarjetas:", M(otras));
            }
            else
            {
                Linea($"Tarjeta{N(v.TicketsTarjetas)}:", M(v.Tarjetas));
            }
            Linea($"Transferencia{N(Math.Max(0, v.TicketsTransferencias - v.TicketsDepositos))}:", M(v.Transferencias - deposito));
            Linea($"Deposito{N(v.TicketsDepositos)}:", M(deposito));
            Linea($"Credito{N(v.TicketsCredito)}:", M(v.Credito));
            Negrita(bytes, true);
            Linea("TOTAL VENTAS:", M(v.Total));
            Negrita(bytes, false);
        }

        // ---------------- ABONOS ----------------
        if (r?.AbonosCredito is { } a && (a.Total != 0m || a.Cantidad > 0))
        {
            var deposito = Math.Min(Math.Max(a.Depositos, 0m), a.Transferencias);
            Titulo($"ABONOS DE CREDITO ({a.Cantidad})");
            Linea("Efectivo:", M(a.Efectivo));
            Linea("Tarjeta:", M(a.Tarjetas));
            Linea("Transferencia:", M(a.Transferencias - deposito));
            if (deposito > 0m) Linea("Deposito:", M(deposito));
            Negrita(bytes, true);
            Linea("TOTAL ABONOS:", M(a.Total));
            Negrita(bytes, false);
            if (a.PendientesValidacion is { Cantidad: > 0 } p)
                AgregarTexto(bytes, $"Por validar: {p.Cantidad} por {M(p.Total)}\n");
        }

        // ---------------- SALDOS ----------------
        if (r?.SaldosClientes?.Depositos is { Total: > 0m } ds)
        {
            Titulo($"SALDOS DE CLIENTES ({ds.Cantidad})");
            Linea("Efectivo:", M(ds.Efectivo));
            Linea("Tarjeta:", M(ds.Tarjetas));
            Linea("Transferencia:", M(ds.Transferencias));
            Linea("Total depositado:", M(ds.Total));
        }

        // ---------------- COTIZACIONES / REMISIONES ----------------
        // Ya vienen sumadas en caja y cobros: aquí solo se desglosan.
        if (r?.DocumentosCobrados is { Cantidad: > 0 } dc)
        {
            Titulo($"COTIZACIONES / REMISIONES ({dc.Cantidad})");
            if (dc.Efectivo != 0m) Linea("Efectivo:", M(dc.Efectivo));
            if (dc.TarjetasCredito != 0m) Linea("Tarjeta credito:", M(dc.TarjetasCredito));
            if (dc.TarjetasDebito != 0m) Linea("Tarjeta debito:", M(dc.TarjetasDebito));
            if (dc.Transferencias - dc.Depositos != 0m) Linea("Transferencia:", M(dc.Transferencias - dc.Depositos));
            if (dc.Depositos != 0m) Linea("Deposito:", M(dc.Depositos));
            if (dc.Cheques != 0m) Linea("Cheque:", M(dc.Cheques));
            Negrita(bytes, true);
            Linea("TOTAL COBRADO:", M(dc.TotalCobrado));
            Negrita(bytes, false);
            if (dc.AnticipoAplicado != 0m) Linea("Aplicado de anticipo:", M(dc.AnticipoAplicado));
            foreach (var doc in dc.Detalle)
                Linea($"  {doc.Remision ?? doc.FolioCobro}", M(doc.Total));
        }

        // ---------------- EFECTIVO ----------------
        if (r?.Caja is { } c)
        {
            Titulo("EFECTIVO EN CAJA");
            Linea("Fondo inicial:", M(c.FondoInicial));
            // ventas_efectivo ya trae el efectivo de cotizaciones/remisiones: se muestra aparte.
            var efectivoDocumentos = Math.Min(r.DocumentosCobrados?.Efectivo ?? 0m, c.VentasEfectivo);
            Linea("+ Ventas en efectivo:", M(c.VentasEfectivo - efectivoDocumentos));
            if (efectivoDocumentos != 0m) Linea("+ Cotiz./remisiones:", M(efectivoDocumentos));
            if (c.Ingresos != 0m) Linea("+ Ingresos:", M(c.Ingresos));
            // caja.egresos ya incluye el saldo devuelto a clientes: va aparte.
            var saldoDevuelto = r.SaldosClientes?.Devoluciones?.Total ?? 0m;
            var egresos = Math.Max(0m, c.Egresos - saldoDevuelto);
            if (egresos != 0m) Linea("- Egresos / gastos:", M(egresos));
            if (saldoDevuelto != 0m) Linea("- Saldo devuelto:", M(saldoDevuelto));
            if (c.Retiros != 0m) Linea("- Retiros:", M(c.Retiros));
            if (c.Devoluciones != 0m) Linea("- Devoluciones:", M(c.Devoluciones));

            if (c.RetirosDetalle is { Count: > 0 })
                foreach (var ret in c.RetirosDetalle)
                    Linea($"  {ret.Folio} {ret.TextoHora}", M(ret.Monto));
        }

        // ---------------- DEVOLUCIONES (solo montos) ----------------
        if (r is not null)
        {
            var devCaja = r.Caja?.Devoluciones ?? 0m;
            var devSaldo = r.SaldosClientes?.Devoluciones?.Total ?? 0m;
            Titulo("DEVOLUCIONES");
            Linea("Devoluciones de venta:", M(devCaja));
            Linea("Saldo devuelto a clientes:", M(devSaldo));
            Negrita(bytes, true);
            Linea("TOTAL DEVOLUCIONES:", M(devCaja + devSaldo));
            Negrita(bytes, false);
        }

        // ---------------- CONTEO DE BILLETES Y MONEDAS ----------------
        if (d.Desglose is { Count: > 0 })
        {
            Titulo("CONTEO DE EFECTIVO");
            var lista = d.Desglose
                .Select(p => (Valor: decimal.TryParse(p.Key, System.Globalization.NumberStyles.Number, CultureInfo.InvariantCulture, out var x) ? x : 0m, Piezas: p.Value))
                .Where(p => p.Valor > 0m && p.Piezas > 0)
                .OrderByDescending(p => p.Valor)
                .ToList();

            var billetes = lista.Where(p => p.Valor >= 20m).ToList();
            var monedas = lista.Where(p => p.Valor < 20m).ToList();

            if (billetes.Count > 0)
            {
                AgregarTexto(bytes, "Billetes:\n");
                foreach (var b in billetes)
                    Linea($"  {b.Piezas} x ${b.Valor:N0}", M(b.Valor * b.Piezas));
            }

            if (monedas.Count > 0)
            {
                AgregarTexto(bytes, "Monedas:\n");
                foreach (var m in monedas)
                    Linea($"  {m.Piezas} x ${(m.Valor < 1m ? m.Valor.ToString("0.00", CultureInfo.InvariantCulture) : m.Valor.ToString("0", CultureInfo.InvariantCulture))}", M(m.Valor * m.Piezas));
            }

            Negrita(bytes, true);
            Linea("TOTAL CONTADO:", M(lista.Sum(p => p.Valor * p.Piezas)));
            Negrita(bytes, false);
        }

        // Lo que marca el sistema contra lo que se contó y se retiró al
        // cerrar. Si se saca todo, la diferencia queda en $0.00.
        var diferencia = d.EfectivoEsperado - d.EfectivoContado;
        SeparadorDoble(bytes, ancho);
        Linea("Efectivo en caja:", M(d.EfectivoEsperado));
        Linea("Monto retirado:", $"-{M(d.EfectivoContado)}");
        Separador(bytes, ancho);
        Negrita(bytes, true);
        Linea("DIFERENCIA:", diferencia < 0m ? $"-{M(-diferencia)}" : M(diferencia));
        Negrita(bytes, false);
        Centrar(bytes);
        Negrita(bytes, true);
        AgregarTexto(bytes, diferencia == 0m
            ? "CAJA EN CERO\n"
            : diferencia > 0m ? $"FALTANTE {M(diferencia)}\n" : $"SOBRANTE {M(-diferencia)}\n");
        Negrita(bytes, false);
        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
            AgregarTexto(bytes, $"Obs: {d.Observaciones}\n");

        Centrar(bytes);
        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, "Entrega: " + (string.IsNullOrWhiteSpace(d.Cajero) ? "Cajero" : d.Cajero) + "\n");
        AgregarTexto(bytes, "\n\n_____________________________\n");
        AgregarTexto(bytes, "Recibe: Supervisor\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // SEGUNDO TICKET DEL CORTE: RETIROS Y CIERRE DEL EFECTIVO
    // =========================================================

    public byte[] ConstruirCorteRetiros(DatosCorte d, string? tienda = null)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();
        string M(decimal v) => $"${v:N2}";
        void Linea(string etiqueta, string valor) => AgregarTexto(bytes, AlinearDosColumnas(etiqueta, valor, ancho));

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        if (formato.MostrarLogo)
        {
            Centrar(bytes);
            AgregarLogo(bytes);
        }

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);
        if (formato.MostrarUnidadOperativa && !string.IsNullOrWhiteSpace(tienda))
            AgregarTexto(bytes, tienda + "\n");

        if (d.EsReimpresion)
            LeyendaCopia(bytes);

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        AgregarTexto(bytes, "RETIROS DE CAJA\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        AgregarTexto(bytes, (d.IdCorte > 0 ? $"CORTE-{d.IdCorte:00000}" : $"TURNO {d.IdTurno}") + "\n");
        Negrita(bytes, false);

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        Linea("Caja:", d.Caja);
        Linea("Cajero:", d.Cajero);
        Linea("Turno:", d.IdTurno.ToString());
        if (!string.IsNullOrWhiteSpace(d.Cierre)) Linea("Cierre:", d.Cierre);
        if (d.EsReimpresion) Linea("Impreso:", DateTime.Now.ToString("dd/MM/yyyy HH:mm"));

        // ---------------- RETIROS DEL TURNO ----------------
        var retiros = d.Resumen?.Caja?.RetirosDetalle ?? new();
        var totalRetiros = retiros.Count > 0 ? retiros.Sum(x => x.Monto) : d.Resumen?.Caja?.Retiros ?? 0m;

        Separador(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, $"RETIROS DEL TURNO ({retiros.Count})\n");
        Negrita(bytes, false);

        if (retiros.Count == 0)
        {
            AgregarTexto(bytes, "Sin retiros parciales en el turno\n");
        }
        else
        {
            foreach (var ret in retiros)
            {
                Linea($"{ret.Folio} {ret.TextoHora}", M(ret.Monto));
                if (!string.IsNullOrWhiteSpace(ret.Supervisor))
                    AgregarTexto(bytes, $"  Recibio: {ret.Supervisor}\n");
            }
        }

        Negrita(bytes, true);
        Linea("TOTAL RETIROS:", M(totalRetiros));
        Negrita(bytes, false);

        // ---------------- ÚLTIMO RETIRO ----------------
        if (retiros.Count > 0)
        {
            var ultimo = retiros.OrderBy(x => x.Hora ?? string.Empty, StringComparer.Ordinal).Last();
            Separador(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, "ULTIMO RETIRO\n");
            Negrita(bytes, false);
            Linea("Folio:", ultimo.Folio ?? string.Empty);
            Linea("Hora:", ultimo.TextoHora);
            if (!string.IsNullOrWhiteSpace(ultimo.Supervisor))
                Linea("Recibio:", ultimo.Supervisor!);
            Negrita(bytes, true);
            Linea("Monto:", M(ultimo.Monto));
            Negrita(bytes, false);
        }

        // ---------------- CIERRE DEL EFECTIVO ----------------
        var diferencia = d.EfectivoEsperado - d.EfectivoContado;
        SeparadorDoble(bytes, ancho);
        Linea("Efectivo en caja:", M(d.EfectivoEsperado));
        Linea("Monto retirado:", $"-{M(d.EfectivoContado)}");
        Separador(bytes, ancho);
        Negrita(bytes, true);
        Linea("DIFERENCIA:", diferencia < 0m ? $"-{M(-diferencia)}" : M(diferencia));
        Negrita(bytes, false);
        Centrar(bytes);
        Negrita(bytes, true);
        AgregarTexto(bytes, diferencia == 0m
            ? "CAJA EN CERO\n"
            : diferencia > 0m ? $"FALTANTE {M(diferencia)}\n" : $"SOBRANTE {M(-diferencia)}\n");
        Negrita(bytes, false);
        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);

        Centrar(bytes);
        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, "Entrega: " + (string.IsNullOrWhiteSpace(d.Cajero) ? "Cajero" : d.Cajero) + "\n");
        AgregarTexto(bytes, "\n\n_____________________________\n");
        AgregarTexto(bytes, "Recibe: Supervisor\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // VALES DE RETIRO PARCIAL DE EFECTIVO (2 tantos)
    // =========================================================

    public async Task<bool> ImprimirRetiroAsync(NovaCoreESDM.Models.Retiros.RetiroRegistrado r)
    {
        // Nombre de la tienda, como en el ticket de venta.
        string tienda;
        try { tienda = await new NovaCoreESDM.Services.Configuration.TerminalConfigurationService().ObtenerOrigenTicketAsync(); }
        catch { tienda = string.Empty; }

        var bytes = new List<byte>();
        bytes.AddRange(ConstruirRetiro(r, "RESGUARDO GAVETA CAJERO", "Firma del SUPERVISOR que retira", tienda));
        bytes.AddRange(ConstruirRetiro(r, "ENTREGA BOVEDA / SUPERVISOR", "Firma del CAJERO que entrega", tienda));
        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Retiro {r.TextoFolio}");
    }


    public byte[] ConstruirRetiro(NovaCoreESDM.Models.Retiros.RetiroRegistrado r, string tanto, string firmaPrincipal, string? tienda = null)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        // Diseño de Grupo Luisfer: logo y nombre de la tienda, como el ticket de venta.
        if (formato.MostrarLogo)
        {
            Centrar(bytes);
            AgregarLogo(bytes);
        }

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        Negrita(bytes, false);
        if (formato.MostrarUnidadOperativa && !string.IsNullOrWhiteSpace(tienda))
            AgregarTexto(bytes, tienda + "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        AgregarTexto(bytes, "RETIRO DE EFECTIVO\n");
        AgregarTexto(bytes, r.TextoFolio + "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        Negrita(bytes, false);
        AgregarTexto(bytes, tanto + "\n");

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        var fecha = DateTime.TryParse(r.Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : DateTime.Now;
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", fecha.ToString("dd/MM/yyyy HH:mm:ss"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Caja:", r.Caja?.Codigo ?? string.Empty, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Cajero:", r.Cajero ?? string.Empty, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Autorizo:", r.Supervisor ?? string.Empty, ancho));
        SeparadorDoble(bytes, ancho);

        Centrar(bytes);
        AgregarTexto(bytes, "MONTO RETIRADO\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        Negrita(bytes, true);
        AgregarTexto(bytes, $"${r.Monto:N2}\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        if (!string.IsNullOrWhiteSpace(r.MontoLetra))
            AgregarTexto(bytes, $"({r.MontoLetra})\n");
        Izquierda(bytes);

        // Lo que marca el sistema contra lo retirado. En el retiro de fin de
        // turno (todo el efectivo) la diferencia queda en $0.00.
        if (r.DisponibleAntes is { } enCaja)
        {
            var queda = r.DisponibleNuevo ?? (enCaja - r.Monto);

            SeparadorDoble(bytes, ancho);
            AgregarTexto(bytes, AlinearDosColumnas("Efectivo en caja:", $"${enCaja:N2}", ancho));
            AgregarTexto(bytes, AlinearDosColumnas("Monto retirado:", $"-${r.Monto:N2}", ancho));
            Separador(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas("DIFERENCIA:", $"${queda:N2}", ancho));
            Negrita(bytes, false);
            if (queda == 0m)
            {
                Centrar(bytes);
                AgregarTexto(bytes, "CAJA EN CERO\n");
                Izquierda(bytes);
            }
            SeparadorDoble(bytes, ancho);
        }

        if (r.Desglose is { Count: > 0 })
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, "Desglose de billetes:\n");
            foreach (var par in r.Desglose.OrderByDescending(p => int.TryParse(p.Key, out var v) ? v : 0))
            {
                var valor = int.TryParse(par.Key, out var v) ? v : 0;
                AgregarTexto(bytes, AlinearDosColumnas($"  {par.Value} x ${valor:N0}", $"${valor * par.Value:N2}", ancho));
            }
        }

        if (!string.IsNullOrWhiteSpace(r.Observaciones))
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, $"Obs: {r.Observaciones}\n");
        }

        Centrar(bytes);
        var codigo = Encoding.ASCII.GetBytes("{B" + r.TextoFolio);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x68, 60 });
        bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)codigo.Length });
        bytes.AddRange(codigo);

        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, "Entrega: " + (r.Cajero ?? "Cajero") + "\n");
        AgregarTexto(bytes, "\n\n_____________________________\n");
        AgregarTexto(bytes, "Recibe: " + (r.Supervisor ?? "Supervisor") + "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, $"\n{tanto}\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, firmaPrincipal + "\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // TICKET DE TRANSFERENCIA / RECEPCIÓN (sin precios)
    // =========================================================

    public async Task<bool> ImprimirTransferenciaAsync(NovaCoreESDM.Models.Transferencias.Transferencia t) =>
        await _printerService.ImprimirAsync(ConstruirTransferencia(t), $"Transferencia {t.TextoFolio}");


    public byte[] ConstruirTransferencia(NovaCoreESDM.Models.Transferencias.Transferencia t)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });
        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        AgregarTexto(bytes, "\n");
        AgregarTexto(bytes, "VALE DE TRASPASO\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        AgregarTexto(bytes, "TRANSFERENCIA\n");
        AgregarTexto(bytes, t.TextoFolio + "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        Negrita(bytes, false);
        AgregarTexto(bytes, "TICKET DE RECEPCION - SIN PRECIOS\n");
        if (t.EntreEmpresas)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "ENTRE EMPRESAS: REQUIERE DOC. FISCAL\n");
            Negrita(bytes, false);
        }

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        var fecha = DateTime.TryParse(t.Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : DateTime.Now;
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", fecha.ToString("dd/MM/yyyy HH:mm"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Sale de:", t.Origen?.Nombre ?? string.Empty, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Entra a:", t.Destino?.Nombre ?? string.Empty, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Envia:", t.Usuario ?? string.Empty, ancho));
        if (!string.IsNullOrWhiteSpace(t.Supervisor))
            AgregarTexto(bytes, AlinearDosColumnas("Autorizo:", t.Supervisor, ancho));
        if (!string.IsNullOrWhiteSpace(t.Observaciones))
            AgregarTexto(bytes, $"Obs: {t.Observaciones}\n");
        SeparadorDoble(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("CANT.  UNIDAD", "CODIGO", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);

        foreach (var d in t.Detalles)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas($"{d.TextoCantidad}  {(d.Unidad ?? d.Presentacion ?? string.Empty).ToUpperInvariant()}", d.Codigo ?? string.Empty, ancho));
            Negrita(bytes, false);
            AgregarTexto(bytes, d.Nombre + "\n");
        }

        Separador(bytes, ancho);
        AgregarTexto(bytes, AlinearDosColumnas("Partidas:", t.Detalles.Count.ToString(), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Total unidades:", NovaCoreESDM.Models.Transferencias.ProductoTransferible.Numero(t.TotalUnidades > 0 ? t.TotalUnidades : t.Detalles.Sum(d => d.Cantidad)), ancho));

        Centrar(bytes);
        var codigo = Encoding.ASCII.GetBytes("{B" + t.TextoFolio);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x68, 60 });
        bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)codigo.Length });
        bytes.AddRange(codigo);
        AgregarTexto(bytes, "\nEscanee este codigo en la bodega\nreceptora para firmar de recibido.\n");

        AgregarTexto(bytes, "\n\n_____________________________\nEntrega (bodega emisora)\n");
        AgregarTexto(bytes, "\n\n_____________________________\nTransporta\n");
        AgregarTexto(bytes, "\n\n_____________________________\nRecibe (bodega receptora)\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // REPORTE DE CIERRE DIARIO DE TRANSFERENCIAS (80mm)
    // =========================================================

    public async Task<bool> ImprimirCierreTransferenciasAsync(NovaCoreESDM.Models.Transferencias.CierreTransferencias c) =>
        await _printerService.ImprimirAsync(ConstruirCierreTransferencias(c), $"Cierre {c.FolioCierre}");


    public byte[] ConstruirCierreTransferencias(NovaCoreESDM.Models.Transferencias.CierreTransferencias c)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });
        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        AgregarTexto(bytes, "\nCIERRE DIARIO DE TRANSFERENCIAS\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, (c.FolioCierre ?? string.Empty) + "\n");
        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        AgregarTexto(bytes, AlinearDosColumnas("Bodega:", c.Bodega?.Nombre ?? string.Empty, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", c.Fecha ?? string.Empty, ancho));
        if (!string.IsNullOrWhiteSpace(c.CerradoPor))
            AgregarTexto(bytes, AlinearDosColumnas("Cerro:", c.CerradoPor, ancho));
        SeparadorDoble(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, $"TRANSFERENCIAS ({c.Transferencias.Count})\n");
        Negrita(bytes, false);
        foreach (var t in c.Transferencias)
        {
            AgregarTexto(bytes, AlinearDosColumnas($"{t.TextoFolio} {t.TextoHora}", t.TextoEstado, ancho));
            AgregarTexto(bytes, $"  {t.Origen?.Codigo ?? t.Origen?.Nombre} -> {t.Destino?.Codigo ?? t.Destino?.Nombre} - {t.Usuario}\n");
        }

        SeparadorDoble(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, "CONSOLIDADO POR PRODUCTO\n");
        AgregarTexto(bytes, AlinearDosColumnas("PRODUCTO", "SAL / ENT", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);
        foreach (var p in c.PorProducto)
        {
            AgregarTexto(bytes, $"{p.Codigo} {p.Nombre}\n");
            AgregarTexto(bytes, AlinearDosColumnas($"  {p.Unidad} -> {p.TextoBodegas}",
                $"{NovaCoreESDM.Models.Transferencias.ProductoTransferible.Numero(p.TotalSalidas)} / {NovaCoreESDM.Models.Transferencias.ProductoTransferible.Numero(p.TotalEntradas)}", ancho));
        }

        if (c.Totales is { } tot)
        {
            SeparadorDoble(bytes, ancho);
            AgregarTexto(bytes, AlinearDosColumnas("Transferencias:", tot.Transferencias.ToString(), ancho));
            AgregarTexto(bytes, AlinearDosColumnas("Salidas / entradas:",
                $"{NovaCoreESDM.Models.Transferencias.ProductoTransferible.Numero(tot.TotalSalidas)} / {NovaCoreESDM.Models.Transferencias.ProductoTransferible.Numero(tot.TotalEntradas)}", ancho));
            AgregarTexto(bytes, AlinearDosColumnas("Conformes / dif. / pend.:", $"{tot.Conformes} / {tot.ConDiferencia} / {tot.Pendientes}", ancho));
            if (tot.EntreEmpresas > 0)
                AgregarTexto(bytes, AlinearDosColumnas("Entre empresas:", tot.EntreEmpresas.ToString(), ancho));
        }

        AgregarTexto(bytes, "\n\n_____________________________\nEncargado que cierra\n");
        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // LEYENDA GIGANTE DE COPIA (toda reimpresión)
    // =========================================================

    private static void LeyendaCopia(List<byte> bytes)
    {
        Centrar(bytes);
        Negrita(bytes, true);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });   // doble alto y ancho
        AgregarTexto(bytes, "*** REIMPRESION ***\n");
        AgregarTexto(bytes, "COPIA\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x01 });   // doble alto
        AgregarTexto(bytes, "NO SURTIR DOBLE\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        Negrita(bytes, false);
    }


    // =========================================================
    // TICKET DE SURTIDO / ALMACÉN (sin precios)
    // =========================================================

    public sealed class DatosSurtido
    {
        public int IdVenta { get; set; }
        public string FolioTicket { get; set; } = string.Empty;
        public string NumeroPase { get; set; } = string.Empty;
        public bool RequiereFactura { get; set; }
        public string Cliente { get; set; } = string.Empty;
        public string Alias { get; set; } = string.Empty;
        public string LugarEntrega { get; set; } = string.Empty;
        public string Observaciones { get; set; } = string.Empty;
        public string Caja { get; set; } = string.Empty;
        public string Cajero { get; set; } = string.Empty;
        public string Vendedor { get; set; } = string.Empty;
        public DateTime Fecha { get; set; } = DateTime.Now;
        public List<TicketVentaDetalle> Productos { get; set; } = new();

        public bool EsReimpresion { get; set; }
        public string ReimpresoPor { get; set; } = string.Empty;

        /// <summary>Lo que escanea el checador de andén.</summary>
        public string CodigoSurtido => $"SURT-{IdVenta}";
    }


    /// <summary>
    /// Orden de surtido para almacén: NO lleva precios ni importes. Folio,
    /// alias, lugar de entrega y observaciones en grande; cantidades y
    /// unidad; código de barras SURT-&lt;id_venta&gt; para el andén.
    /// </summary>
    public async Task<bool> ImprimirSurtidoAsync(DatosSurtido d) =>
        await _printerService.ImprimirAsync(
            ConstruirSurtido(d),
            d.EsReimpresion ? $"Reimpresion surtido {d.FolioTicket}" : $"Surtido {d.FolioTicket}");


    /// <summary>Bytes ESC/POS de la orden de surtido (público para poder revisarlo sin impresora).</summary>
    public byte[] ConstruirSurtido(DatosSurtido d)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        if (d.EsReimpresion)
        {
            LeyendaCopia(bytes);
            Centrar(bytes);
            AgregarTexto(bytes, $"Reimpreso: {DateTime.Now:dd/MM/yyyy HH:mm}\n");
            if (!string.IsNullOrWhiteSpace(d.ReimpresoPor))
                AgregarTexto(bytes, $"Autorizo: {d.ReimpresoPor}\n");
            SeparadorDoble(bytes, ancho);
        }

        Centrar(bytes);
        Negrita(bytes, true);
        AgregarTexto(bytes, "ORDEN DE SURTIDO\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, (d.RequiereFactura ? "[FACTURA]" : "[MOSTRADOR]") + "\n");

        // Pase (o folio) en tamaño 3x.
        var numero = string.IsNullOrWhiteSpace(d.NumeroPase) ? d.FolioTicket : d.NumeroPase;
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x22 });
        Negrita(bytes, true);
        AgregarTexto(bytes, $"#{numero}\n");
        Negrita(bytes, false);
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });

        // Quién y a dónde, en doble tamaño.
        var nombre = string.IsNullOrWhiteSpace(d.Alias) ? d.Cliente : d.Alias;
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
        if (!string.IsNullOrWhiteSpace(nombre))
            AgregarTexto(bytes, nombre.Trim().ToUpperInvariant() + "\n");
        if (!string.IsNullOrWhiteSpace(d.LugarEntrega))
            AgregarTexto(bytes, "ENTREGA: " + d.LugarEntrega.Trim().ToUpperInvariant() + "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });

        if (!string.IsNullOrWhiteSpace(d.Observaciones))
        {
            bytes.AddRange(new byte[] { 0x1D, 0x21, 0x01 });
            Negrita(bytes, true);
            AgregarTexto(bytes, "OBS: " + d.Observaciones.Trim() + "\n");
            Negrita(bytes, false);
            bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
        }

        Izquierda(bytes);
        SeparadorDoble(bytes, ancho);
        AgregarTexto(bytes, AlinearDosColumnas("Ticket:", d.FolioTicket, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", d.Fecha.ToString("dd/MM/yyyy HH:mm"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Cobro:", string.IsNullOrWhiteSpace(d.Cajero) ? d.Caja : $"{d.Caja} {d.Cajero}", ancho));
        if (!string.IsNullOrWhiteSpace(d.Vendedor))
            AgregarTexto(bytes, AlinearDosColumnas("Capturo:", d.Vendedor, ancho));
        if (!string.IsNullOrWhiteSpace(d.Alias) && !string.IsNullOrWhiteSpace(d.Cliente))
            AgregarTexto(bytes, AlinearDosColumnas("Cliente:", d.Cliente, ancho));
        SeparadorDoble(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("CANT.", "SURTIDO", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);

        foreach (var producto in d.Productos)
        {
            var cantidad = producto.Cantidad == decimal.Truncate(producto.Cantidad)
                ? producto.Cantidad.ToString("0", CultureInfo.InvariantCulture)
                : producto.Cantidad.ToString("0.000", CultureInfo.InvariantCulture);

            // Cantidad grande para que se lea de lejos; descripción completa abajo.
            bytes.AddRange(new byte[] { 0x1D, 0x21, 0x11 });
            Negrita(bytes, true);
            AgregarTexto(bytes, cantidad);
            bytes.AddRange(new byte[] { 0x1D, 0x21, 0x00 });
            AgregarTexto(bytes, string.IsNullOrWhiteSpace(producto.Presentacion) ? "\n" : $"  {producto.Presentacion.ToUpperInvariant()}\n");
            Negrita(bytes, false);
            AgregarTexto(bytes, producto.Producto + "\n");
            if (!string.IsNullOrWhiteSpace(producto.Ubicacion))
            {
                Negrita(bytes, true);
                AgregarTexto(bytes, $"UBICACION: {producto.Ubicacion.Trim()}\n");
                Negrita(bytes, false);
            }
            AgregarTexto(bytes, "[  ] surtido\n");
            Separador(bytes, ancho);
        }

        AgregarTexto(bytes, AlinearDosColumnas("Renglones:", d.Productos.Count.ToString(), ancho));

        Centrar(bytes);
        var datos = Encoding.ASCII.GetBytes("{B" + d.CodigoSurtido);
        AgregarTexto(bytes, "\n");
        bytes.AddRange(new byte[] { 0x1D, 0x68, 80 });
        bytes.AddRange(new byte[] { 0x1D, 0x77, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x48, 2 });
        bytes.AddRange(new byte[] { 0x1D, 0x6B, 73, (byte)datos.Length });
        bytes.AddRange(datos);
        AgregarTexto(bytes, "\nSIN PRECIOS - USO INTERNO\nEntregar en anden contra este ticket.\n");
        AgregarTexto(bytes, "\n\n_____________________________\nRecibio / Entrego\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return bytes.ToArray();
    }


    // =========================================================
    // COMPROBANTE DE DEVOLUCIÓN (CHG-0006)
    // =========================================================

    public sealed class DatosDevolucion
    {
        public string FolioDevolucion { get; set; } = string.Empty;
        public string FolioTicket { get; set; } = string.Empty;
        public string FechaVenta { get; set; } = string.Empty;
        public DateTime Fecha { get; set; } = DateTime.Now;
        public string Caja { get; set; } = string.Empty;
        public string Cajero { get; set; } = string.Empty;
        public string Autorizo { get; set; } = string.Empty;
        public string Motivo { get; set; } = string.Empty;
        public decimal Importe { get; set; }
        public List<TicketVentaDetalle> Productos { get; set; } = new();
    }


    public async Task<bool> ImprimirDevolucionAsync(DatosDevolucion d)
    {
        var formato = _formatoService.Obtener();
        var ancho = formato.AnchoCaracteres;
        var bytes = new List<byte>();

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        Centrar(bytes);
        Negrita(bytes, true);
        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");
        AgregarTexto(bytes, "\nCOMPROBANTE DE DEVOLUCION\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, $"{d.FolioDevolucion}\n\n");

        Izquierda(bytes);
        AgregarTexto(bytes, AlinearDosColumnas("Ticket:", d.FolioTicket, ancho));
        if (!string.IsNullOrWhiteSpace(d.FechaVenta))
            AgregarTexto(bytes, AlinearDosColumnas("Fecha de venta:", d.FechaVenta, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Fecha:", d.Fecha.ToString("dd/MM/yyyy HH:mm"), ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Caja:", d.Caja, ancho));
        AgregarTexto(bytes, AlinearDosColumnas("Cajero:", d.Cajero, ancho));
        Separador(bytes, ancho);

        Negrita(bytes, true);
        AgregarTexto(bytes, "PRODUCTOS DEVUELTOS\n");
        Negrita(bytes, false);
        AgregarTexto(bytes, "\n");

        foreach (var producto in d.Productos)
        {
            AgregarTexto(bytes, $"{producto.Producto}\n");

            if (!string.IsNullOrWhiteSpace(producto.Presentacion))
                AgregarTexto(bytes, $"{producto.Presentacion}\n");

            var cantidad = producto.Cantidad.ToString("0.##", CultureInfo.InvariantCulture);

            AgregarTexto(
                bytes,
                AlinearDosColumnas(
                    $"{cantidad} x ${producto.PrecioUnitario:N2}",
                    $"${producto.Importe:N2}",
                    ancho));

            AgregarTexto(bytes, "\n");
        }

        SeparadorDoble(bytes, ancho);
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("EFECTIVO DEVUELTO:", $"${d.Importe:N2}", ancho));
        Negrita(bytes, false);
        Separador(bytes, ancho);

        if (!string.IsNullOrWhiteSpace(d.Motivo))
            AgregarTexto(bytes, $"Motivo: {d.Motivo}\n");

        if (!string.IsNullOrWhiteSpace(d.Autorizo))
            AgregarTexto(bytes, $"Autorizo: {d.Autorizo}\n");

        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        Centrar(bytes);
        AgregarTexto(bytes, "Firma del cliente\n");

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });

        return await _printerService.ImprimirAsync(bytes.ToArray(), $"Devolucion {d.FolioDevolucion}");
    }


    // =========================================================
    // CONSTRUIR EL TICKET
    // =========================================================

    private static byte[] ConstruirTicket(
        TicketVenta ticket,
        TicketFormatConfiguration formato,
        bool incluirPagare = true)
    {
        var bytes = new List<byte>();
        var ancho = formato.AnchoCaracteres;

        // Inicializar impresora
        bytes.AddRange(new byte[] { 0x1B, 0x40 });


        // =====================================================
        // LOGO
        // =====================================================

        if (formato.MostrarLogo)
        {
            Centrar(bytes);
            AgregarLogo(bytes);
        }


        // =====================================================
        // ENCABEZADO
        // =====================================================

        Centrar(bytes);
        Negrita(bytes, true);

        foreach (var linea in formato.Encabezado)
            AgregarTexto(bytes, linea + "\n");

        Negrita(bytes, false);

        if (formato.MostrarUnidadOperativa &&
            !string.IsNullOrWhiteSpace(ticket.UnidadOperativa))
        {
            AgregarTexto(bytes, ticket.UnidadOperativa + "\n");
        }


        // =====================================================
        // AVISO DE REIMPRESIÓN
        // =====================================================

        if (ticket.EsReimpresion)
        {
            LeyendaCopia(bytes);

            var fechaReimpresion =
                ticket.FechaReimpresion ?? DateTime.Now;

            AgregarTexto(
                bytes,
                $"Reimpreso: {fechaReimpresion:dd/MM/yyyy HH:mm}\n");

            if (!string.IsNullOrWhiteSpace(ticket.ReimpresoPor))
                AgregarTexto(bytes, $"Autorizo: {ticket.ReimpresoPor}\n");
        }


        // =====================================================
        // TÍTULO SEGÚN EL TIPO DE OPERACIÓN
        // =====================================================

        Negrita(bytes, true);
        AgregarTexto(bytes, ticket.EsCredito ? "COMPROBANTE DE CREDITO\n" : "TICKET DE VENTA\n");
        Negrita(bytes, false);


        // =====================================================
        // DATOS DE LA VENTA
        // =====================================================

        Izquierda(bytes);
        Separador(bytes, ancho);

        AgregarTexto(bytes, $"Ticket: {ticket.FolioTicket}\n");
        AgregarTexto(bytes, $"Fecha: {ticket.Fecha:dd/MM/yyyy HH:mm}\n");
        AgregarTexto(bytes, $"Caja: {ticket.Caja}\n");

        if (formato.MostrarCajero)
            AgregarTexto(bytes, $"Cajero: {ticket.Cajero}\n");

        if (!string.IsNullOrWhiteSpace(ticket.Capturista) &&
            !string.Equals(ticket.Capturista.Trim(), ticket.Cajero?.Trim(), StringComparison.OrdinalIgnoreCase))
            AgregarTexto(bytes, $"Capturo: {ticket.Capturista}\n");

        if (!string.IsNullOrWhiteSpace(ticket.NombreClienteImpreso) && !ticket.EsCredito)
            AgregarTexto(bytes, $"Cliente: {ticket.NombreClienteImpreso}\n");

        Separador(bytes, ancho);


        // =====================================================
        // PRODUCTOS
        // =====================================================

        Negrita(bytes, true);
        AgregarTexto(bytes, "PRODUCTOS\n");
        Negrita(bytes, false);

        // Compacto: el nombre en un renglón y debajo, con sangría,
        // "cantidad presentación x precio" con el importe a la derecha.
        foreach (var producto in ticket.Productos)
        {
            AgregarLineaProducto(
                bytes,
                producto.Producto,
                producto.Presentacion,
                producto.Cantidad,
                producto.PrecioUnitario,
                producto.Importe,
                ancho,
                negativo: false,
                unidad: producto.UnidadMedida);

            // Reimpresión: lo que ya se devolvió de este renglón.
            if (producto.CantidadDevuelta > 0m || producto.ImporteDevuelto > 0m)
            {
                var cantidadDevuelta =
                    producto.CantidadDevuelta == decimal.Truncate(producto.CantidadDevuelta)
                        ? producto.CantidadDevuelta.ToString("0", CultureInfo.InvariantCulture)
                        : producto.CantidadDevuelta.ToString("0.000", CultureInfo.InvariantCulture);

                var unidadDevuelta = string.IsNullOrWhiteSpace(producto.UnidadMedida)
                    ? string.Empty
                    : " " + producto.UnidadMedida.Trim().ToUpperInvariant();

                AgregarTexto(bytes, AlinearDosColumnas(
                    $"  DEVUELTO {cantidadDevuelta}{unidadDevuelta}",
                    $"-${producto.ImporteDevuelto:N2}",
                    ancho));
            }
        }


        // =====================================================
        // PRODUCTOS CANCELADOS CON AUTORIZACIÓN (CHG-0002)
        // =====================================================

        if (ticket.ProductosCancelados.Count > 0)
        {
            Separador(bytes, ancho);

            Negrita(bytes, true);
            AgregarTexto(bytes, "PRODUCTOS CANCELADOS\n");
            Negrita(bytes, false);

            foreach (var cancelado in ticket.ProductosCancelados)
            {
                AgregarLineaProducto(
                    bytes,
                    cancelado.Producto,
                    cancelado.Presentacion,
                    cancelado.Cantidad,
                    cancelado.PrecioUnitario,
                    cancelado.Importe,
                    ancho,
                    negativo: true);

                if (!string.IsNullOrWhiteSpace(cancelado.Autorizo))
                    AgregarTexto(bytes, $"  Autorizo: {cancelado.Autorizo}\n");
            }
        }


        // =====================================================
        // TOTALES
        // =====================================================

        Separador(bytes, ancho);

        AgregarTexto(
            bytes,
            AlinearDosColumnas("SUBTOTAL:", $"${ticket.Subtotal:N2}", ancho));

        // Una sola línea con todos los impuestos (IVA + IEPS) que YA vienen
        // dentro del total: no se suman. Las ventas viejas traen 0 (antes el
        // servidor no los guardaba) y entonces no se imprime nada.
        var impuestosIncluidos = ticket.Iva + ticket.Ieps;

        if (formato.MostrarImpuestos && impuestosIncluidos > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("IMPUESTOS INCLUIDOS:", $"${impuestosIncluidos:N2}", ancho));
        }

        Negrita(bytes, true);

        AgregarTexto(
            bytes,
            AlinearDosColumnas("TOTAL:", $"${ticket.Total:N2}", ancho));

        Negrita(bytes, false);

        // Reimpresión con devoluciones: cada DEV-… y el total que quedó.
        if (ticket.Devoluciones.Count > 0 || ticket.TotalNeto is not null)
        {
            Separador(bytes, ancho);
            AgregarTexto(bytes, "DEVOLUCIONES\n");

            foreach (var (folio, forma, importe) in ticket.Devoluciones)
                AgregarTexto(bytes, AlinearDosColumnas($" {folio} {forma}".TrimEnd(), $"-${importe:N2}", ancho));

            if (ticket.TotalNeto is { } neto)
            {
                Negrita(bytes, true);
                AgregarTexto(bytes, AlinearDosColumnas("TOTAL NETO:", $"${neto:N2}", ancho));
                Negrita(bytes, false);
            }
        }

        SeparadorDoble(bytes, ancho);


        // =====================================================
        // FORMA DE PAGO
        // =====================================================

        Negrita(bytes, true);
        AgregarTexto(bytes, "FORMA DE PAGO\n");
        Negrita(bytes, false);

        var hayDesglose =
            ticket.Efectivo > 0 ||
            ticket.Tarjeta > 0 ||
            ticket.Transferencia > 0 ||
            ticket.PagadoConSaldo > 0 ||
            ticket.OtrosPagos.Count > 0;

        if (ticket.Efectivo > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Efectivo:", $"${ticket.Efectivo:N2}", ancho));
        }

        if (ticket.Tarjeta > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Tarjeta:", $"${ticket.Tarjeta:N2}", ancho));

            // Detalle de cada voucher: terminal, autorización y tarjeta.
            foreach (var pago in ticket.PagosTarjeta)
            {
                var tipo = pago.EsDebito ? "Debito" : "Credito";
                var cabecera = string.IsNullOrWhiteSpace(pago.Terminal) ? tipo : $"{pago.Terminal} {tipo}";

                AgregarTexto(bytes, AlinearDosColumnas($" {cabecera}", $"${pago.Importe:N2}", ancho));

                var detalle = string.IsNullOrWhiteSpace(pago.Autorizacion) ? string.Empty : $" Aut. {pago.Autorizacion}";

                if (!string.IsNullOrWhiteSpace(pago.UltimosDigitos))
                    detalle += $"  Tarj. ****{pago.UltimosDigitos}";

                if (detalle.Length > 0)
                    AgregarTexto(bytes, detalle + "\n");

                if (!string.IsNullOrWhiteSpace(pago.NombreCliente))
                    AgregarTexto(bytes, $" Cliente: {pago.NombreCliente}\n");
            }
        }

        if (ticket.Transferencia > 0)
        {
            // El depósito viene incluido en la transferencia: se separa.
            var deposito = Math.Min(Math.Max(ticket.Deposito, 0m), ticket.Transferencia);
            var transferencia = ticket.Transferencia - deposito;

            if (transferencia > 0)
                AgregarTexto(
                    bytes,
                    AlinearDosColumnas("Transferencia:", $"${transferencia:N2}", ancho));

            if (deposito > 0)
                AgregarTexto(
                    bytes,
                    AlinearDosColumnas("Deposito:", $"${deposito:N2}", ancho));

            foreach (var cuenta in ticket.CuentasTransferencia)
                AgregarTexto(bytes, $" A: {cuenta}\n");

            // Quien transfirió (si ya salió arriba como «Cliente:», no se repite).
            foreach (var cliente in ticket.ClientesTransferencia)
                if (ticket.EsCredito ||
                    !string.Equals(cliente.Trim(), ticket.NombreClienteImpreso, StringComparison.OrdinalIgnoreCase))
                    AgregarTexto(bytes, $" Cliente: {cliente}\n");
        }

        if (ticket.PagadoConSaldo > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Saldo del cliente:", $"${ticket.PagadoConSaldo:N2}", ancho));

            if (!string.IsNullOrWhiteSpace(ticket.ClienteSaldo))
                AgregarTexto(bytes, $" De: {ticket.ClienteSaldo}\n");

            if (ticket.SaldoClienteRestante is { } restante)
                AgregarTexto(bytes, AlinearDosColumnas(" Le queda de saldo:", $"${restante:N2}", ancho));
        }

        foreach (var (forma, importe) in ticket.OtrosPagos)
        {
            var etiqueta = (string.IsNullOrWhiteSpace(forma) ? "Otro" : forma.Trim()) + ":";
            AgregarTexto(bytes, AlinearDosColumnas(etiqueta, $"${importe:N2}", ancho));
        }

        // Reimpresiones: si el servidor no entrega el desglose,
        // se imprime solo el monto pagado.
        if (!hayDesglose && ticket.Pagado > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Pagado:", $"${ticket.Pagado:N2}", ancho));
        }

        if (!hayDesglose && ticket.Pagado <= 0 && ticket.EsCredito)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Credito:", $"${ticket.Total:N2}", ancho));
        }

        if (ticket.Recibido > 0 && ticket.Efectivo > 0)
        {
            AgregarTexto(
                bytes,
                AlinearDosColumnas("Recibido:", $"${ticket.Recibido:N2}", ancho));

            AgregarTexto(
                bytes,
                AlinearDosColumnas("Cambio:", $"${ticket.Cambio:N2}", ancho));
        }


        // =====================================================
        // CRÉDITO: SALDOS Y FIRMA DE CONFORMIDAD
        // =====================================================

        if (ticket.EsCredito)
            AgregarBloqueCredito(bytes, ticket, ancho);


        // =====================================================
        // PIE
        // =====================================================

        Separador(bytes, ancho);
        Centrar(bytes);

        // Como SAN: «13 ARTICULOS VENDIDOS» (suma de cantidades vendidas).
        if (formato.MostrarArticulosVendidos && ticket.Productos.Count > 0)
        {
            var articulos = ticket.Productos.Sum(p => p.Cantidad);
            AgregarTexto(bytes, $"{articulos.ToString("#,##0.###", System.Globalization.CultureInfo.InvariantCulture)} ARTICULOS VENDIDOS\n\n");
        }

        if (!string.IsNullOrWhiteSpace(formato.MensajeFinal))
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, formato.MensajeFinal + "\n");
            Negrita(bytes, false);
        }

        foreach (var linea in formato.Pie)
            AgregarTexto(bytes, linea + "\n");

        if (formato.PoliticasCambio.Count > 0)
        {
            AgregarTexto(bytes, "\n");
            foreach (var linea in formato.PoliticasCambio)
                AgregarTexto(bytes, linea + "\n");
        }

        AgregarTexto(bytes, $"Ticket: {ticket.FolioTicket}\n\n");


        // =====================================================
        // FACTURA ELECTRÓNICA (timbrada al cobrar)
        // =====================================================

        if (ticket.TieneFactura)
        {
            SeparadorDoble(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, "FACTURA ELECTRONICA CFDI 4.0\n");
            Negrita(bytes, false);
            if (!string.IsNullOrWhiteSpace(ticket.FacturaSerieFolio))
                AgregarTexto(bytes, $"Factura: {ticket.FacturaSerieFolio}\n");
            AgregarTexto(bytes, $"Folio fiscal (UUID):\n{ticket.FacturaUuid}\n");
            if (!string.IsNullOrWhiteSpace(ticket.FacturaFechaTimbrado))
                AgregarTexto(bytes, $"Timbrado: {ticket.FacturaFechaTimbrado}\n");
            if (!string.IsNullOrWhiteSpace(ticket.FacturaSelloCorto))
                AgregarTexto(bytes, $"Sello: ...{ticket.FacturaSelloCorto}\n");
            if (ticket.FacturaTotal is { } totalCfdi && totalCfdi != ticket.Total)
                AgregarTexto(bytes, $"Total CFDI: ${totalCfdi:N2} (redondeo SAT)\n");
            AgregarTexto(bytes, "\n");
        }
        else if (ticket.FacturaPendiente)
        {
            SeparadorDoble(bytes, ancho);
            Negrita(bytes, true);
            AgregarTexto(bytes, "FACTURA EN PROCESO\n");
            Negrita(bytes, false);
            AgregarTexto(bytes, "Su factura se timbrara en breve y se\nenviara a su correo. Tambien puede\nfacturar en el portal con este ticket.\n\n");
        }


        // =====================================================
        // QR
        // =====================================================

        if (formato.MostrarQr &&
            !string.IsNullOrWhiteSpace(ticket.ContenidoQr))
        {
            if (ticket.TieneFactura)
                AgregarTexto(bytes, "Verifique su factura en el SAT:\n");
            else if (!string.IsNullOrWhiteSpace(formato.TextoQr))
                AgregarTexto(bytes, formato.TextoQr + "\n");

            AgregarQr(bytes, ticket.ContenidoQr);

            // Plazo para facturar, en un solo renglón justo debajo del QR
            // (no aplica si la venta ya se facturó).
            if (!ticket.TieneFactura && !string.IsNullOrWhiteSpace(formato.TextoAvisoQr))
            {
                Negrita(bytes, true);
                AgregarTexto(bytes, formato.TextoAvisoQr + "\n");
                Negrita(bytes, false);
            }

            AgregarTexto(bytes, "\n");
        }


        // El «Código de venta» (UUID) ya no se imprime: el QR lleva lo necesario para facturar.

        AgregarTexto(
            bytes,
            new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));


        // Corte parcial
        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });


        // =====================================================
        // PAGARÉ DEL BANCO (cobro directo con el lector)
        // =====================================================
        //
        // BBVA exige dos copias: la del comercio (con la firma
        // cuando la tarjeta la pide) y la del cliente.

        foreach (var pago in ticket.PagosTarjeta)
        {
            if (!incluirPagare || pago.Pagare is null)
                continue;

            AgregarPagare(bytes, ticket, pago, formato, "COMERCIO");
            AgregarPagare(bytes, ticket, pago, formato, "CLIENTE");
        }


        return bytes.ToArray();
    }


    /// <summary>
    /// Venta a crédito: cliente, saldo anterior, importe de la nota, saldo
    /// actual y firma de conformidad (sin saldo anterior, solo el importe).
    /// </summary>
    private static void AgregarBloqueCredito(List<byte> bytes, TicketVenta ticket, int ancho)
    {
        Separador(bytes, ancho);
        Izquierda(bytes);
        Negrita(bytes, true);
        AgregarTexto(bytes, "VENTA A CREDITO\n");
        Negrita(bytes, false);

        if (!string.IsNullOrWhiteSpace(ticket.CreditoCliente))
            AgregarTexto(bytes, AlinearDosColumnas("Cliente:", ticket.CreditoCliente, ancho));

        // Venta mixta: abono inicial de contado y el resto a crédito.
        var abono = Math.Min(Math.Max(ticket.CreditoAbonoInicial, 0m), ticket.Total);
        var aCredito = ticket.Total - abono;

        if (ticket.CreditoSaldoAnterior is { } anterior)
            AgregarTexto(bytes, AlinearDosColumnas("Saldo anterior:", $"${anterior:N2}", ancho));

        AgregarTexto(bytes, AlinearDosColumnas("Importe de la nota:", $"${ticket.Total:N2}", ancho));

        if (abono > 0)
        {
            AgregarTexto(bytes, AlinearDosColumnas("Abono inicial:", $"-${abono:N2}", ancho));
            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas("A CREDITO:", $"${aCredito:N2}", ancho));
            Negrita(bytes, false);
        }

        if (ticket.CreditoSaldoAnterior is { } previo)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, AlinearDosColumnas("SALDO ACTUAL:", $"${previo + aCredito:N2}", ancho));
            Negrita(bytes, false);
        }

        Centrar(bytes);
        AgregarTexto(bytes, "\n\n\n_____________________________\n");
        AgregarTexto(bytes, "Firma de conformidad del cliente\n");
        AgregarTexto(bytes, abono > 0
            ? "Acepto el cargo del resto de esta\nnota a mi cuenta de credito.\n"
            : "Acepto el cargo de esta nota a mi\ncuenta de credito.\n");
    }


    // =========================================================
    // PAGARÉ (formato de "Ejemplos de Tickets" de TOTAL POS SDK)
    // =========================================================

    public const string LeyendaPagare =
        "Por este pagare me obligo incondicionalmente a pagar a la orden del banco " +
        "acreditante el importe de este titulo. Este pagare procede del contrato de " +
        "apertura de credito que el banco acreditante y el tarjetahabiente tienen celebrado.";

    private static void AgregarPagare(
        List<byte> bytes,
        TicketVenta ticket,
        TicketPagoTarjeta pago,
        TicketFormatConfiguration formato,
        string copia)
    {
        var d = pago.Pagare!;
        var ancho = formato.AnchoCaracteres;

        bytes.AddRange(new byte[] { 0x1B, 0x40 });

        Centrar(bytes);

        if (d.EsSimulador)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "*** PRUEBA - SIN VALOR ***\n");
            Negrita(bytes, false);
        }

        Negrita(bytes, true);
        AgregarTexto(bytes, "BBVA\n");

        // Nombre (primera línea del encabezado) y domicilio del comercio.
        var encabezado = formato.Encabezado.Where(l => !string.IsNullOrWhiteSpace(l)).ToList();

        AgregarTexto(bytes, (encabezado.FirstOrDefault() ?? ticket.Empresa) + "\n");
        Negrita(bytes, false);

        foreach (var linea in encabezado.Skip(1))
            AgregarTexto(bytes, linea + "\n");

        if (!string.IsNullOrWhiteSpace(ticket.UnidadOperativa))
            AgregarTexto(bytes, ticket.UnidadOperativa + "\n");

        if (ticket.EsReimpresion)
        {
            Negrita(bytes, true);
            AgregarTexto(bytes, "*** REIMPRESION ***\n");
            Negrita(bytes, false);
        }

        AgregarTexto(bytes, "\n");

        Izquierda(bytes);

        if (!string.IsNullOrWhiteSpace(d.Afiliacion))
            AgregarTexto(bytes, $"AFILIACION: {d.Afiliacion}\n");

        Negrita(bytes, true);
        AgregarTexto(bytes, (string.IsNullOrWhiteSpace(d.NombreTransaccion) ? (d.Operacion ?? "VENTA") : d.NombreTransaccion).ToUpperInvariant() + "\n");
        Negrita(bytes, false);

        if (!string.IsNullOrWhiteSpace(d.Ultimos4))
            AgregarTexto(bytes, $"TARJETA: ************{d.Ultimos4}\n");

        var marca = string.Join(" ", new[]
        {
            d.Marca,
            d.Producto == "DEBITO" ? "DEBITO" : d.Producto == "CREDITO" ? "CREDITO" : null
        }.Where(t => !string.IsNullOrWhiteSpace(t)));

        if (marca.Length > 0)
            AgregarTexto(bytes, marca.ToUpperInvariant() + "\n");

        if (!string.IsNullOrWhiteSpace(d.Emisor))
            AgregarTexto(bytes, d.Emisor.ToUpperInvariant() + "\n");

        Negrita(bytes, true);
        AgregarTexto(bytes, $"APROBADA: {d.Autorizacion ?? pago.Autorizacion}\n");
        Negrita(bytes, false);

        if (d.FormatoTransaccion.Length > 0)
            AgregarTexto(bytes, d.FormatoTransaccion + "\n");

        if (!string.IsNullOrWhiteSpace(d.Arqc))
            AgregarTexto(bytes, $"ARQC: {d.Arqc}\n");

        if (!string.IsNullOrWhiteSpace(d.Aid))
            AgregarTexto(bytes, $"AID: {d.Aid}\n");

        if (!string.IsNullOrWhiteSpace(d.Aplicacion))
            AgregarTexto(bytes, $"{d.Aplicacion}\n");

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, AlinearDosColumnas("IMPORTE:", $"${pago.Importe:N2} M.N.", ancho));
        Negrita(bytes, false);
        AgregarTexto(bytes, "\n");

        var operador = string.Join(" ", new[] { ticket.Caja, ticket.Cajero }.Where(t => !string.IsNullOrWhiteSpace(t)));

        if (operador.Length > 0)
            AgregarTexto(bytes, $"OPER: {operador}\n");

        if (!string.IsNullOrWhiteSpace(d.ReferenciaFinanciera))
            AgregarTexto(bytes, $"REF: {d.ReferenciaFinanciera}\n");

        if (!string.IsNullOrWhiteSpace(d.NumeroTerminal))
            AgregarTexto(bytes, $"CAJA: {d.NumeroTerminal}\n");

        if (!string.IsNullOrWhiteSpace(d.Secuencia))
            AgregarTexto(bytes, $"SEC TNX: {d.Secuencia}\n");

        AgregarTexto(bytes, $"TICKET: {ticket.FolioTicket}\n");
        AgregarTexto(bytes, "\n");

        foreach (var linea in Envolver(LeyendaPagare, ancho))
            AgregarTexto(bytes, linea + "\n");

        AgregarTexto(bytes, "\n");
        Centrar(bytes);

        // Firma: la decide el chip de la tarjeta (la informa el banco).
        switch (d.Firma)
        {
            case "ELECTRONICA":
                foreach (var linea in Envolver("AUTORIZADO MEDIANTE FIRMA ELECTRONICA", ancho))
                    AgregarTexto(bytes, linea + "\n");
                break;

            case "SIN_FIRMA":
                foreach (var linea in Envolver("AUTORIZADO SIN FIRMA", ancho))
                    AgregarTexto(bytes, linea + "\n");
                break;

            default:
                // Autógrafa (o sin dato): espacio para firmar en la copia del comercio.
                if (copia == "COMERCIO")
                {
                    AgregarTexto(bytes, "\n\n\n");
                    AgregarTexto(bytes, new string('_', Math.Min(32, ancho)) + "\n");
                    AgregarTexto(bytes, "FIRMA\n");
                }
                break;
        }

        if (!string.IsNullOrWhiteSpace(d.Tarjetahabiente))
            AgregarTexto(bytes, d.Tarjetahabiente.ToUpperInvariant() + "\n");

        var fecha = ticket.EsReimpresion || string.IsNullOrWhiteSpace(d.FechaBanco)
            ? ticket.Fecha.ToString("dd/MM/yyyy HH:mm:ss")
            : d.FechaBanco;

        AgregarTexto(bytes, fecha + "\n\n");

        foreach (var linea in Envolver("PAGARE NEGOCIABLE UNICAMENTE EN INSTITUCIONES DE CREDITO", ancho))
            AgregarTexto(bytes, linea + "\n");

        AgregarTexto(bytes, "\n");
        Negrita(bytes, true);
        AgregarTexto(bytes, $"- {copia} -\n");
        Negrita(bytes, false);

        AgregarTexto(bytes, new string('\n', Math.Max(0, formato.LineasEnBlancoAlFinal)));

        if (formato.CortarPapel)
            bytes.AddRange(new byte[] { 0x1D, 0x56, 0x01 });
    }


    /// <summary>Parte un texto largo en renglones del ancho del papel (por palabras).</summary>
    public static List<string> Envolver(string texto, int ancho)
    {
        var lineas = new List<string>();
        var actual = new StringBuilder();

        foreach (var palabra in (texto ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (actual.Length > 0 && actual.Length + 1 + palabra.Length > ancho)
            {
                lineas.Add(actual.ToString());
                actual.Clear();
            }

            if (actual.Length > 0)
                actual.Append(' ');

            actual.Append(palabra);
        }

        if (actual.Length > 0)
            lineas.Add(actual.ToString());

        return lineas;
    }


    // =========================================================
    // HELPERS
    // =========================================================

    /// <summary>
    /// La impresora recibe ASCII. Quitamos los acentos (á -> a)
    /// para que no salgan signos "?" en el ticket.
    /// </summary>
    private static string Sanitizar(string texto)
    {
        if (string.IsNullOrEmpty(texto))
            return string.Empty;

        // Símbolos que la térmica (ASCII) imprime como «?».
        texto = texto
            .Replace("→", "->").Replace("←", "<-")
            .Replace("·", "-").Replace("—", "-").Replace("–", "-")
            .Replace("✓", "OK").Replace("⚠", "!").Replace("“", "\"").Replace("”", "\"")
            .Replace("«", "\"").Replace("»", "\"").Replace("…", "...");

        var descompuesto =
            texto.Normalize(NormalizationForm.FormD);

        var sb =
            new StringBuilder(descompuesto.Length);

        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c)
                == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            sb.Append(c);
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }


    private static void AgregarTexto(
        List<byte> bytes,
        string texto)
    {
        bytes.AddRange(
            Encoding.ASCII.GetBytes(
                Sanitizar(texto)));
    }


    private static void Centrar(List<byte> bytes)
    {
        bytes.AddRange(new byte[] { 0x1B, 0x61, 0x01 });
    }


    private static void Izquierda(List<byte> bytes)
    {
        bytes.AddRange(new byte[] { 0x1B, 0x61, 0x00 });
    }


    private static void Negrita(List<byte> bytes, bool activa)
    {
        bytes.AddRange(
            new byte[]
            {
                0x1B,
                0x45,
                activa ? (byte)0x01 : (byte)0x00
            });
    }


    /// <summary>
    /// Un producto en dos renglones:
    ///   MAIZENA NATURAL 95GR
    ///     1 Kilogramo x $15.00                $15.00
    /// Si el nombre ya trae la presentación al final ("… - Kilogramo") no
    /// se repite. Lo que venga después de la presentación (" - PROMO …")
    /// va en un tercer renglón.
    /// </summary>
    private static void AgregarLineaProducto(
        List<byte> bytes,
        string? nombre,
        string? presentacion,
        decimal cantidad,
        decimal precioUnitario,
        decimal importe,
        int ancho,
        bool negativo,
        string? unidad = null)
    {
        nombre = (nombre ?? string.Empty).Trim();
        presentacion = (presentacion ?? string.Empty).Trim();
        unidad = (unidad ?? string.Empty).Trim().ToUpperInvariant();

        var basePresentacion = presentacion;
        var extra = string.Empty;
        var corte = presentacion.IndexOf(" - ", StringComparison.Ordinal);

        if (corte > 0)
        {
            basePresentacion = presentacion[..corte].Trim();
            extra = presentacion[(corte + 3)..].Trim();
        }

        if (basePresentacion.Length > 0 &&
            nombre.EndsWith(" - " + basePresentacion, StringComparison.OrdinalIgnoreCase))
        {
            nombre = nombre[..^(basePresentacion.Length + 3)].TrimEnd();
        }

        // Como SAN: «10 PZA X $25.00=   $250.00». La presentación pasa al
        // renglón del nombre solo si la unidad no la dice ya (Pieza = PZA).
        if (unidad.Length > 0)
        {
            if (basePresentacion.Length > 0 && !PresentacionEsUnidad(basePresentacion, unidad))
                nombre = $"{nombre} ({basePresentacion})";

            AgregarTexto(bytes, nombre + "\n");

            var cantidadSan =
                cantidad == decimal.Truncate(cantidad)
                    ? cantidad.ToString("0", CultureInfo.InvariantCulture)
                    : cantidad.ToString("0.000", CultureInfo.InvariantCulture);

            var signoSan = negativo ? "-" : string.Empty;
            var izquierdaSan = $"  {signoSan}{cantidadSan} {unidad} X ${precioUnitario:N2}=";
            var derechaSan = $"{signoSan}${importe:N2}";

            if (Sanitizar(izquierdaSan).Length + Sanitizar(derechaSan).Length + 1 > ancho)
                izquierdaSan = $"  {signoSan}{cantidadSan} X ${precioUnitario:N2}=";

            AgregarTexto(bytes, AlinearDosColumnas(izquierdaSan, derechaSan, ancho));

            if (extra.Length > 0)
                AgregarTexto(bytes, $"  {extra}\n");

            return;
        }

        AgregarTexto(bytes, nombre + "\n");

        // Por peso con 3 decimales (0.250 = 250 gramos); por pieza sin decimales.
        var textoCantidad =
            cantidad == decimal.Truncate(cantidad)
                ? cantidad.ToString("0", CultureInfo.InvariantCulture)
                : cantidad.ToString("0.000", CultureInfo.InvariantCulture);

        var signo = negativo ? "-" : string.Empty;

        var izquierda = basePresentacion.Length > 0
            ? $"  {signo}{textoCantidad} {basePresentacion} x ${precioUnitario:N2}"
            : $"  {signo}{textoCantidad} x ${precioUnitario:N2}";

        var derecha = $"{signo}${importe:N2}";

        // Si la presentación es muy larga y no cabe con el importe, se
        // quita del renglón para que siempre se lean cantidad y precio.
        if (Sanitizar(izquierda).Length + Sanitizar(derecha).Length + 1 > ancho)
            izquierda = $"  {signo}{textoCantidad} x ${precioUnitario:N2}";

        AgregarTexto(bytes, AlinearDosColumnas(izquierda, derecha, ancho));

        if (extra.Length > 0)
            AgregarTexto(bytes, $"  {extra}\n");
    }


    // «Pieza» con PZA, «Kilo» con KG…: la unidad ya dice la presentación.
    private static bool PresentacionEsUnidad(string presentacion, string unidad)
    {
        var p = presentacion.Trim().ToUpperInvariant()
            .Replace("Á", "A").Replace("É", "E").Replace("Í", "I").Replace("Ó", "O").Replace("Ú", "U");

        if (p == unidad)
            return true;

        return unidad switch
        {
            "PZA" or "PZ" or "PZAS" => p is "PIEZA" or "PIEZAS" or "PZA" or "PZ",
            "KG" or "KGS" => p is "KILO" or "KILOS" or "KILOGRAMO" or "KILOGRAMOS" or "KG",
            "GR" or "GRA" or "G" => p is "GRAMO" or "GRAMOS" or "GR",
            "LT" or "L" => p is "LITRO" or "LITROS" or "LT",
            "CAJ" or "CJ" => p is "CAJA" or "CJ",
            "BT" or "BTO" => p is "BULTO" or "BT",
            "PQ" or "PAQ" => p is "PAQUETE" or "PQ",
            "CBT" or "CUB" => p is "CUBETA" or "CBT",
            "BOL" or "BSA" => p is "BOLSA",
            "COSTAL" or "CTL" => p is "COSTAL",
            _ => false,
        };
    }


    private static void Separador(List<byte> bytes, int ancho)
    {
        AgregarTexto(bytes, new string('-', ancho) + "\n");
    }


    private static void SeparadorDoble(List<byte> bytes, int ancho)
    {
        AgregarTexto(bytes, new string('=', ancho) + "\n");
    }


    /// <summary>
    /// Un código largo (UUID) en renglones completos: si no cabe en el ancho
    /// del ticket se corta después de un guion, nunca a media palabra.
    /// </summary>
    private static string PartirCodigo(string codigo, int ancho)
    {
        codigo = (codigo ?? string.Empty).Trim();

        if (ancho <= 0 || codigo.Length <= ancho)
            return codigo;

        var renglones = new System.Collections.Generic.List<string>();
        var resto = codigo;

        while (resto.Length > ancho)
        {
            var corte = resto.LastIndexOf('-', ancho - 1);
            var largo = corte > 0 ? corte + 1 : ancho;
            renglones.Add(resto[..largo]);
            resto = resto[largo..];
        }

        renglones.Add(resto);
        return string.Join("\n", renglones);
    }


    private static string AlinearDosColumnas(
        string izquierda,
        string derecha,
        int ancho)
    {
        izquierda = Sanitizar(izquierda);
        derecha = Sanitizar(derecha);

        var espacios =
            ancho - izquierda.Length - derecha.Length;

        // Etiqueta corta («Cajero:») con un valor largo: el valor baja al
        // siguiente renglón en lugar de recortar la etiqueta.
        if (espacios < 1 && izquierda.EndsWith(':') && izquierda.Length <= 24)
            return izquierda + "\n  " + derecha + "\n";

        if (espacios < 1)
        {
            // Si no cabe, recortamos el texto de la izquierda.
            var maximo =
                Math.Max(0, ancho - derecha.Length - 1);

            if (izquierda.Length > maximo)
                izquierda = izquierda.Substring(0, maximo);

            espacios = 1;
        }

        return izquierda
               + new string(' ', espacios)
               + derecha
               + "\n";
    }


    private static void AgregarQr(
        List<byte> bytes,
        string contenido)
    {
        if (string.IsNullOrWhiteSpace(contenido))
            return;

        var datos =
            Encoding.UTF8.GetBytes(contenido);

        // =====================================================
        // MODELO QR
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1D, 0x28, 0x6B,
                0x04, 0x00,
                0x31, 0x41,
                0x32, 0x00
            });


        // =====================================================
        // TAMAÑO QR
        // 1 - 16
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1D, 0x28, 0x6B,
                0x03, 0x00,
                0x31, 0x43,
                0x06
            });


        // =====================================================
        // CORRECCIÓN DE ERROR
        // 0x31 = Nivel M
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1D, 0x28, 0x6B,
                0x03, 0x00,
                0x31, 0x45,
                0x31
            });


        // =====================================================
        // GUARDAR INFORMACIÓN DEL QR
        // =====================================================

        var longitud =
            datos.Length + 3;

        var pL =
            (byte)(longitud & 0xFF);

        var pH =
            (byte)((longitud >> 8) & 0xFF);


        bytes.AddRange(
            new byte[]
            {
                0x1D, 0x28, 0x6B,
                pL, pH,
                0x31, 0x50, 0x30
            });


        bytes.AddRange(
            datos);


        // =====================================================
        // IMPRIMIR QR
        // =====================================================

        bytes.AddRange(
            new byte[]
            {
                0x1D, 0x28, 0x6B,
                0x03, 0x00,
                0x31, 0x51, 0x30
            });
    }
    
    
    
    // =========================================================
// LOGO GRUPO LUISFER
// =========================================================

private static void AgregarLogo(
    List<byte> bytes)
{
    try
    {
        var uri =
            new Uri(
                "avares://PuntoDeVenta/Assets/logo_grupo_luisfer.png"
            );

        using var stream =
            AssetLoader.Open(uri);

        using var original =
            SKBitmap.Decode(stream);

        if (original is null)
        {
            Console.WriteLine(
                "No fue posible decodificar el logo."
            );

            return;
        }


        // =====================================================
        // REDIMENSIONAR
        // =====================================================

        const int anchoLogo =
            360;

        var proporcion =
            (double)anchoLogo /
            original.Width;

        var altoLogo =
            Math.Max(
                1,
                (int)Math.Round(
                    original.Height *
                    proporcion
                )
            );


        var info =
            new SKImageInfo(
                anchoLogo,
                altoLogo,
                SKColorType.Rgba8888,
                SKAlphaType.Premul
            );


        using var redimensionada =
            original.Resize(
                info,
                SKFilterQuality.High
            );


        if (redimensionada is null)
        {
            Console.WriteLine(
                "No fue posible redimensionar el logo."
            );

            return;
        }


        // =====================================================
        // CONVERTIR A RASTER ESC/POS
        // =====================================================

        var ancho =
            redimensionada.Width;

        var alto =
            redimensionada.Height;

        var bytesPorFila =
            (ancho + 7) / 8;


        // GS v 0
        bytes.AddRange(
            new byte[]
            {
                0x1D,
                0x76,
                0x30,
                0x00
            }
        );


        // Ancho en bytes
        bytes.Add(
            (byte)(
                bytesPorFila &
                0xFF
            )
        );

        bytes.Add(
            (byte)(
                (
                    bytesPorFila >>
                    8
                ) &
                0xFF
            )
        );


        // Alto en puntos
        bytes.Add(
            (byte)(
                alto &
                0xFF
            )
        );

        bytes.Add(
            (byte)(
                (
                    alto >>
                    8
                ) &
                0xFF
            )
        );


        // =====================================================
        // PIXELES
        // =====================================================

        for (
            var y = 0;
            y < alto;
            y++
        )
        {
            for (
                var byteX = 0;
                byteX < bytesPorFila;
                byteX++
            )
            {
                byte valor =
                    0;


                for (
                    var bit = 0;
                    bit < 8;
                    bit++
                )
                {
                    var x =
                        (byteX * 8)
                        + bit;


                    if (x >= ancho)
                        continue;


                    var pixel =
                        redimensionada.GetPixel(
                            x,
                            y
                        );


                    // Transparencia = blanco
                    if (pixel.Alpha < 20)
                        continue;


                    // Convertir RGB a luminosidad
                    var luminosidad =
                        (
                            pixel.Red * 0.299
                            +
                            pixel.Green * 0.587
                            +
                            pixel.Blue * 0.114
                        );


                    /*
                     * Threshold:
                     *
                     * menor = negro
                     * mayor = blanco
                     *
                     * 210 conserva bastante bien
                     * amarillos/verdes del logo.
                     */
                    var esNegro =
                        luminosidad < 210;


                    if (esNegro)
                    {
                        valor |=
                            (byte)(
                                0x80 >>
                                bit
                            );
                    }
                }


                bytes.Add(
                    valor
                );
            }
        }


        AgregarTexto(
            bytes,
            "\n"
        );
    }
    catch (Exception ex)
    {
        Console.WriteLine(
            $"No fue posible cargar el logo del ticket: {ex.Message}"
        );
    }
}


}