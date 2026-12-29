using System;
using System.Collections.Generic;
using System.Linq;

namespace NovaCoreESDM.Services.Offline;

/// <summary>
/// Venta hecha sin internet. Se guarda completa en la caja y se envía
/// al servidor (api/pos/ventas/sincronizar) cuando regresa la conexión.
/// </summary>
public sealed class VentaOffline
{
    public const string EstadoBorrador = "BORRADOR";
    public const string EstadoPendiente = "PENDIENTE";
    public const string EstadoEnviada = "ENVIADA";
    public const string EstadoRechazada = "RECHAZADA";

    /// <summary>Identificador único: con él el servidor nunca la duplica.</summary>
    public string Uuid { get; set; } = Guid.NewGuid().ToString();

    /// <summary>Folio interno de la venta (SC-CAJA-AAMMDD-HHMMSS-XXXX), único aunque no haya internet.</summary>
    public string Folio { get; set; } = string.Empty;

    /// <summary>
    /// Folio de ticket impreso, con el mismo formato que los demás
    /// (UO-SERIE-00000000), apartado del consecutivo de la caja al cobrar.
    /// Vacío si la caja aún no conocía su serie (se imprime el folio interno).
    /// </summary>
    public string FolioTicket { get; set; } = string.Empty;
    public string SerieTicket { get; set; } = string.Empty;
    public long NumeroTicket { get; set; }

    public string Estado { get; set; } = EstadoBorrador;

    /// <summary>CONTADO o CREDITO. A crédito no lleva pagos (igual que en línea).</summary>
    public string TipoVenta { get; set; } = "CONTADO";
    public int? IdCliente { get; set; }
    public string NombreCliente { get; set; } = string.Empty;

    public bool EsCredito => string.Equals(TipoVenta, "CREDITO", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Cancelada en la caja antes de enviarse (con autorización de un
    /// administrador): se envía ya cancelada y el servidor regresa el inventario.
    /// </summary>
    public CancelacionVentaOffline? Cancelacion { get; set; }

    /// <summary>Productos quitados de la venta antes de cobrarla (CHG-0002).</summary>
    public List<ProductoCanceladoVenta> ProductosCancelados { get; set; } = new();

    public int IdEmpresa { get; set; }
    public int IdUnidadOperativa { get; set; }
    public int IdCaja { get; set; }
    public int IdTurno { get; set; }
    public string CodigoCaja { get; set; } = string.Empty;

    public int IdUsuario { get; set; }
    public string Usuario { get; set; } = string.Empty;
    public string NombreCajero { get; set; } = string.Empty;

    /// <summary>Cuándo se creó la venta (hora local de la caja).</summary>
    public DateTime FechaCreacion { get; set; } = DateTime.Now;

    /// <summary>Cuándo se cobró (hora local de la caja). Es la fecha que queda en el servidor.</summary>
    public DateTime? FechaCobro { get; set; }

    public List<LineaVentaOffline> Lineas { get; set; } = new();
    public List<PagoVentaOffline> Pagos { get; set; } = new();

    public decimal Recibido { get; set; }
    public decimal Cambio { get; set; }

    // --- Resultado del envío ---
    public int Intentos { get; set; }
    public string UltimoError { get; set; } = string.Empty;
    public DateTime? FechaEnvio { get; set; }
    public int? IdVentaServidor { get; set; }
    public string FolioTicketServidor { get; set; } = string.Empty;
    public List<string> Avisos { get; set; } = new();

    public decimal Total => Lineas.Sum(l => l.Importe);
    public decimal Pagado => Pagos.Sum(p => p.Importe);
}


/// <summary>
/// Producto quitado de una venta (CHG-0002). Sin conexión viaja con la venta
/// en «productos_cancelados» para que el servidor guarde la trazabilidad.
/// </summary>
public sealed class ProductoCanceladoVenta
{
    public const string TipoLineaEliminada = "LINEA_ELIMINADA";
    public const string TipoCantidadReducida = "CANTIDAD_REDUCIDA";

    public int IdProducto { get; set; }
    public int IdPresentacion { get; set; }
    public string Producto { get; set; } = string.Empty;
    public string Presentacion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal PrecioUnitario { get; set; }
    public decimal Importe { get; set; }
    public string Tipo { get; set; } = TipoLineaEliminada;
    public bool RequirioAutorizacion { get; set; }
    public int IdUsuarioAutoriza { get; set; }
    public string UsuarioAutoriza { get; set; } = string.Empty;
    public string NombreAutoriza { get; set; } = string.Empty;

    /// <summary>Por qué se quitó (SQL 233). null = deshacer lo último, no se pregunta.</summary>
    public string? Motivo { get; set; }
    public string? MotivoDetalle { get; set; }

    public DateTime Fecha { get; set; } = DateTime.Now;
}


public sealed class CancelacionVentaOffline
{
    public string Motivo { get; set; } = string.Empty;
    public int IdUsuarioAutoriza { get; set; }
    public string UsuarioAutoriza { get; set; } = string.Empty;
    public string NombreAutoriza { get; set; } = string.Empty;
    public DateTime Fecha { get; set; } = DateTime.Now;
}


public sealed class LineaVentaOffline
{
    public int IdProducto { get; set; }
    public int IdPresentacion { get; set; }
    public string Nombre { get; set; } = string.Empty;
    public string NombrePresentacion { get; set; } = string.Empty;
    public string UnidadMedida { get; set; } = string.Empty;
    public string CodigoBarras { get; set; } = string.Empty;
    public string Categoria { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public decimal FactorConversion { get; set; } = 1m;

    /// <summary>El cajero cambió cuánto contiene (el servidor usa FactorConversion).</summary>
    public bool FactorModificado { get; set; }

    /// <summary>«8 KG» para el ticket cuando FactorModificado.</summary>
    public string TextoContenido { get; set; } = string.Empty;

    public decimal PrecioUnitario { get; set; }
    public string TipoPrecio { get; set; } = "MENUDEO";

    /// <summary>
    /// El precio se eligió a mano (no es el que pone el sistema): al pasar la
    /// venta al servidor se vuelve a poner, porque al agregar el producto el
    /// servidor le da el sugerido.
    /// </summary>
    public bool PrecioElegido { get; set; }

    /// <summary>Igual que el servidor: cantidad × precio redondeado a 2 decimales.</summary>
    public decimal Importe => Math.Round(Cantidad * PrecioUnitario, 2, MidpointRounding.AwayFromZero);
}


public sealed class PagoVentaOffline
{
    public int IdFormaPago { get; set; }
    public decimal Importe { get; set; }
    public string Referencia { get; set; } = string.Empty;
    public string Autorizacion { get; set; } = string.Empty;

    /// <summary>Terminal bancaria con la que se cobró (catálogo del ERP).</summary>
    public int? IdTpvBancaria { get; set; }

    /// <summary>Datos del banco si se cobró directo con el lector (null en captura manual).</summary>
    public NovaCoreESDM.Models.Ventas.DetalleTarjetaPago? DetalleTarjeta { get; set; }

    /// <summary>Pago con tarjeta: nombre del cliente o titular (opcional).</summary>
    public string? NombreCliente { get; set; }
}
