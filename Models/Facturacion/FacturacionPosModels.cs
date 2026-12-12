using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Facturacion;

// =============================================================
// Timbrar la factura al cobrar (venta POS con requiere_factura).
// La venta ya está cobrada: si el PAC falla, la factura queda
// pendiente y se reintenta; nunca se revierte el cobro.
// =============================================================

public static class EstadoFactura
{
    public const string Timbrada = "TIMBRADA";
    public const string Pendiente = "PENDIENTE";
    public const string Error = "ERROR";
}


public class ClaveSat
{
    [JsonPropertyName("clave")]
    public string Clave { get; set; } = string.Empty;

    [JsonPropertyName("descripcion")]
    public string Descripcion { get; set; } = string.Empty;

    public string Texto => string.IsNullOrWhiteSpace(Descripcion) ? Clave : $"{Clave} · {Descripcion}";

    public override string ToString() => Texto;
}


public class ClienteFactura
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("rfc")]
    public string? Rfc { get; set; }

    [JsonPropertyName("regimen_fiscal")]
    public string? RegimenFiscal { get; set; }

    [JsonPropertyName("codigo_postal")]
    public string? CodigoPostal { get; set; }

    public string TextoFiscal =>
        string.Join(" · ", new[]
        {
            Rfc,
            string.IsNullOrWhiteSpace(RegimenFiscal) ? null : $"Rég. {RegimenFiscal}",
            string.IsNullOrWhiteSpace(CodigoPostal) ? null : $"CP {CodigoPostal}"
        }.Where(t => !string.IsNullOrWhiteSpace(t)));
}


/// <summary>GET api/pos/ventas/{id}/factura/preparar.</summary>
public class PreparacionFactura
{
    [JsonPropertyName("cliente")]
    public ClienteFactura? Cliente { get; set; }

    [JsonPropertyName("uso_cfdi")]
    public string? UsoCfdi { get; set; }

    [JsonPropertyName("forma_pago_sat")]
    public string? FormaPagoSat { get; set; }

    [JsonPropertyName("metodo_pago_sat")]
    public string? MetodoPagoSat { get; set; }

    [JsonPropertyName("usos_cfdi")]
    public List<ClaveSat> UsosCfdi { get; set; } = new();

    [JsonPropertyName("formas_pago")]
    public List<ClaveSat> FormasPago { get; set; } = new();

    [JsonPropertyName("correo")]
    public string? Correo { get; set; }

    [JsonPropertyName("puede_facturar")]
    public bool PuedeFacturar { get; set; }

    [JsonPropertyName("motivo")]
    public string? Motivo { get; set; }

    [JsonPropertyName("codigo")]
    public string? Codigo { get; set; }

    /// <summary>Si ya está facturada, la factura existente (mismo bloque que facturar).</summary>
    [JsonPropertyName("factura")]
    public ResultadoFactura? Factura { get; set; }
}


/// <summary>POST api/pos/ventas/{id}/facturar.</summary>
public class FacturarVentaRequest
{
    [JsonPropertyName("uso_cfdi")]
    public string UsoCfdi { get; set; } = "G01";

    [JsonPropertyName("forma_pago_sat")]
    public string FormaPagoSat { get; set; } = "01";

    [JsonPropertyName("correo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Correo { get; set; }
}


/// <summary>Resultado de facturar / consultar la factura de una venta.</summary>
public class ResultadoFactura
{
    [JsonPropertyName("estado")]
    public string Estado { get; set; } = EstadoFactura.Pendiente;

    [JsonPropertyName("id_factura")]
    public int? IdFactura { get; set; }

    [JsonPropertyName("uuid")]
    public string? Uuid { get; set; }

    [JsonPropertyName("serie_folio")]
    public string? SerieFolio { get; set; }

    [JsonPropertyName("fecha_timbrado")]
    public string? FechaTimbrado { get; set; }

    [JsonPropertyName("sello_corto")]
    public string? SelloCorto { get; set; }

    [JsonPropertyName("url_verificacion")]
    public string? UrlVerificacion { get; set; }

    [JsonPropertyName("url_pdf")]
    public string? UrlPdf { get; set; }

    [JsonPropertyName("mensaje")]
    public string? Mensaje { get; set; }

    [JsonPropertyName("sugerencia")]
    public string? Sugerencia { get; set; }

    [JsonPropertyName("correo_enviado")]
    public bool? CorreoEnviado { get; set; }

    /// <summary>Respuesta ambigua del PAC: NO se reintenta, alguien lo revisa en el portal del PAC.</summary>
    [JsonPropertyName("requiere_revision")]
    public bool RequiereRevision { get; set; }

    public bool EsTimbrada => Estado == EstadoFactura.Timbrada && !string.IsNullOrWhiteSpace(Uuid);
    public bool EsPendiente => Estado == EstadoFactura.Pendiente;
    public bool EsError => Estado == EstadoFactura.Error;
}


/// <summary>GET api/pos/facturas/pendientes.</summary>
public class FacturaPendiente
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("folio_ticket")]
    public string? FolioTicket { get; set; }

    [JsonPropertyName("cliente")]
    public string? Cliente { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("estado")]
    public string Estado { get; set; } = EstadoFactura.Pendiente;

    [JsonPropertyName("mensaje")]
    public string? Mensaje { get; set; }

    [JsonPropertyName("fecha")]
    public string? Fecha { get; set; }

    public bool EsError => Estado == EstadoFactura.Error;

    public string TextoEstado => EsError ? "Error" : "Pendiente";

    public string TextoFecha =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)
            : Fecha ?? string.Empty;
}


/// <summary>"factura" en cancelaciones/{id} (para reimprimir con los datos fiscales).</summary>
public class FacturaDeVenta
{
    [JsonPropertyName("estado")]
    public string? Estado { get; set; }

    [JsonPropertyName("uuid")]
    public string? Uuid { get; set; }

    [JsonPropertyName("serie_folio")]
    public string? SerieFolio { get; set; }

    [JsonPropertyName("fecha_timbrado")]
    public string? FechaTimbrado { get; set; }

    [JsonPropertyName("sello_corto")]
    public string? SelloCorto { get; set; }

    [JsonPropertyName("url_verificacion")]
    public string? UrlVerificacion { get; set; }
}
