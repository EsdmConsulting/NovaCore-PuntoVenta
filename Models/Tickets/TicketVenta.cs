using System;
using System.Collections.Generic;
using System.Linq;

namespace NovaCoreESDM.Models.Tickets;

public class TicketVenta
{
    // =========================================================
    // EMPRESA / SUCURSAL
    // =========================================================

    public string Empresa { get; set; } =
        "GRUPO LUISFER";

    public string Sistema { get; set; } =
        "NOVACORE";

    public string UnidadOperativa { get; set; } =
        string.Empty;


    // =========================================================
    // TICKET
    // =========================================================

    public string FolioTicket { get; set; } =
        string.Empty;

    public DateTime Fecha { get; set; } =
        DateTime.Now;

    public string Caja { get; set; } =
        string.Empty;

    public string Cajero { get; set; } =
        string.Empty;

    public string Uuid { get; set; } = string.Empty;


    // =========================================================
    // PRODUCTOS
    // =========================================================

    public List<TicketVentaDetalle> Productos { get; set; } =
        new();

    /// <summary>Productos quitados con autorización de un administrador (CHG-0002).</summary>
    public List<TicketPagoTarjeta> PagosTarjeta { get; set; } = new();

    public List<TicketProductoCancelado> ProductosCancelados { get; set; } =
        new();


    // =========================================================
    // TOTALES
    // =========================================================

    public decimal Subtotal { get; set; }

    public decimal Iva { get; set; }

    public decimal Ieps { get; set; }

    public decimal Total { get; set; }


    // =========================================================
    // PAGO
    // =========================================================

    public string FormaPago { get; set; } =
        string.Empty;

    public decimal Efectivo { get; set; }

    public decimal Tarjeta { get; set; }

    public decimal Transferencia { get; set; }

    /// <summary>Parte de <see cref="Transferencia"/> que fue por depósito bancario.</summary>
    public decimal Deposito { get; set; }

    /// <summary>Reimpresión: pagos con otra forma (ni efectivo, tarjeta, transferencia ni saldo).</summary>
    public List<(string Forma, decimal Importe)> OtrosPagos { get; set; } = new();

    /// <summary>Pagado con el saldo (monedero) del cliente.</summary>
    public decimal PagadoConSaldo { get; set; }

    /// <summary>De quién es el saldo con el que se pagó.</summary>
    public string? ClienteSaldo { get; set; }

    /// <summary>Lo que le quedó de saldo después de la compra.</summary>
    public decimal? SaldoClienteRestante { get; set; }

    /// <summary>Reimpresión: devoluciones hechas sobre el ticket («DEV-… Efectivo  -$34.00»).</summary>
    public List<(string Folio, string Forma, decimal Importe)> Devoluciones { get; set; } = new();

    /// <summary>Total menos lo devuelto (solo si hubo devoluciones).</summary>
    public decimal? TotalNeto { get; set; }

    /// <summary>Cuenta(s) a la(s) que transfirió el cliente: «BANORTE ****7823».</summary>
    public List<string> CuentasTransferencia { get; set; } = new();

    /// <summary>Nombre de quien hizo la transferencia (obligatorio al cobrar).</summary>
    public List<string> ClientesTransferencia { get; set; } = new();

    /// <summary>
    /// «Cliente:» del encabezado: el de la venta y, si no hay, quien hizo
    /// la transferencia.
    /// </summary>
    public string NombreClienteImpreso =>
        !string.IsNullOrWhiteSpace(ClienteTicket)
            ? ClienteTicket.Trim()
            : ClientesTransferencia.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim() ?? string.Empty;

    public decimal Recibido { get; set; }

    public decimal Cambio { get; set; }


    // =========================================================
    // QR
    // =========================================================

    public string ContenidoQr { get; set; } =
        string.Empty;


    // =========================================================
    // PAGO (cuando no se conoce el desglose por forma de pago)
    // =========================================================

    public decimal Pagado { get; set; }


    // =========================================================
    // PIE DINÁMICO (especificación Luis Fer, requerimiento 3)
    // =========================================================

    /// <summary>Quien capturó el ticket en la caja que solo vende (envío F6).</summary>
    public string Capturista { get; set; } = string.Empty;

    /// <summary>
    /// Nombre que se imprime como «Cliente:» (cliente de mostrador del envío
    /// o cliente elegido). Vacío = no se imprime. En crédito lo pone su bloque.
    /// </summary>
    public string ClienteTicket { get; set; } = string.Empty;

    /// <summary>Cliente acreditado (venta a crédito).</summary>
    public string CreditoCliente { get; set; } = string.Empty;

    /// <summary>Saldo del cliente antes de esta nota (null = no se pudo consultar).</summary>
    public decimal? CreditoSaldoAnterior { get; set; }

    /// <summary>Venta mixta: lo pagado de contado antes de dejar el resto a crédito.</summary>
    public decimal CreditoAbonoInicial { get; set; }

    public bool EsCredito =>
        (FormaPago ?? string.Empty).StartsWith("Cr", StringComparison.OrdinalIgnoreCase) &&
        (FormaPago ?? string.Empty).Contains("dito", StringComparison.OrdinalIgnoreCase);


    // =========================================================
    // REIMPRESIÓN
    // =========================================================

    public bool EsReimpresion { get; set; }


    // =========================================================
    // FACTURA TIMBRADA AL COBRAR (fase 3)
    // =========================================================

    public string FacturaSerieFolio { get; set; } = string.Empty;
    public string FacturaUuid { get; set; } = string.Empty;
    public string FacturaFechaTimbrado { get; set; } = string.Empty;
    public string FacturaSelloCorto { get; set; } = string.Empty;

    /// <summary>Se pidió factura pero el SAT no la timbró todavía.</summary>
    public bool FacturaPendiente { get; set; }

    public bool TieneFactura => !string.IsNullOrWhiteSpace(FacturaUuid);

    /// <summary>
    /// Total del CFDI (parámetro tt de la URL del SAT). Puede diferir un
    /// centavo del ticket por el redondeo de impuestos por concepto.
    /// </summary>
    public decimal? FacturaTotal
    {
        get
        {
            if (!TieneFactura || string.IsNullOrWhiteSpace(ContenidoQr))
                return null;

            var i = ContenidoQr.IndexOf("&tt=", StringComparison.OrdinalIgnoreCase);
            if (i < 0)
                return null;

            var resto = ContenidoQr[(i + 4)..];
            var fin = resto.IndexOf('&');
            var texto = fin < 0 ? resto : resto[..fin];

            return decimal.TryParse(texto, System.Globalization.NumberStyles.Number,
                System.Globalization.CultureInfo.InvariantCulture, out var total) ? total : null;
        }
    }

    // Administrador que autorizó la reimpresión
    public string ReimpresoPor { get; set; } =
        string.Empty;

    public DateTime? FechaReimpresion { get; set; }


    // =========================================================
    // QR POR DEFECTO
    // =========================================================

    // Destino del QR de todos los tickets (venta, sin conexión y
    // reimpresión): el portal donde el cliente factura su compra.
    public const string UrlPlataforma =
        "https://grupoluisfer.com/portal-de-facturacion";


    // =========================================================
    // TICKET DE MUESTRA (para probar y diseñar el formato)
    // =========================================================

    public static TicketVenta CrearMuestra() =>
        new()
        {
            UnidadOperativa = "SUCURSAL DE PRUEBA",
            FolioTicket = "PV-000-X-00000000",
            Fecha = DateTime.Now,
            Caja = "CAJA-PRUEBA",
            Cajero = "CAJERO DE PRUEBA",

            Productos = new List<TicketVentaDetalle>
            {
                new()
                {
                    Producto = "REFRESCO COLA 600 ML",
                    Presentacion = "Pieza",
                    Cantidad = 2,
                    PrecioUnitario = 25m,
                    Importe = 50m
                },
                new()
                {
                    Producto = "BOTANA SABOR QUESO",
                    Presentacion = "Bolsa 150 g",
                    Cantidad = 1,
                    PrecioUnitario = 30m,
                    Importe = 30m
                },
                new()
                {
                    Producto = "JAMON DE PAVO",
                    Presentacion = "Kilo",
                    Cantidad = 0.5m,
                    PrecioUnitario = 40m,
                    Importe = 20m
                }
            },

            Subtotal = 100m,
            Iva = 16m,
            Total = 116m,

            FormaPago = "Efectivo",
            Efectivo = 116m,
            Recibido = 200m,
            Cambio = 84m,

            ContenidoQr = UrlPlataforma
        };
}


/// <summary>Pago con tarjeta: terminal, autorización y tarjeta (para aclaraciones).</summary>
public class TicketPagoTarjeta
{
    /// <summary>"BBVA AFIL ***8793" o el nombre de la terminal.</summary>
    public string Terminal { get; set; } = string.Empty;

    public string Autorizacion { get; set; } = string.Empty;

    public string UltimosDigitos { get; set; } = string.Empty;

    public bool EsDebito { get; set; }

    public decimal Importe { get; set; }

    /// <summary>Nombre del cliente o titular que dio el cajero (opcional).</summary>
    public string NombreCliente { get; set; } = string.Empty;

    /// <summary>
    /// Cobro directo con el lector del banco: con esto se imprime el pagaré
    /// (copia comercio y cliente). null = voucher capturado a mano.
    /// </summary>
    public NovaCoreESDM.Models.Ventas.DetalleTarjetaPago? Pagare { get; set; }
}


/// <summary>Producto quitado con autorización (CHG-0002): sale en el ticket.</summary>
public class TicketProductoCancelado
{
    public string Producto { get; set; } = string.Empty;
    public string Presentacion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Importe { get; set; }
    public string Autorizo { get; set; } = string.Empty;
}


public class TicketVentaDetalle
{
    public string Producto { get; set; } =
        string.Empty;

    public string Presentacion { get; set; } =
        string.Empty;

    public decimal Cantidad { get; set; }

    /// <summary>Unidad de la presentación (PZA, KG, CAJ…): «10 PZA X $25.00=» como en SAN.</summary>
    public string UnidadMedida { get; set; } = string.Empty;

    public decimal PrecioUnitario { get; set; }

    public decimal Importe { get; set; }

    /// <summary>Pasillo/ubicación en bodega (solo para la orden de surtido).</summary>
    public string? Ubicacion { get; set; }

    /// <summary>Clave del producto (se antepone al nombre en el pase de caja, como SAN).</summary>
    public string? Codigo { get; set; }

    /// <summary>Reimpresión: lo que ya se devolvió de este renglón (0 = nada).</summary>
    public decimal CantidadDevuelta { get; set; }

    public decimal ImporteDevuelto { get; set; }
}