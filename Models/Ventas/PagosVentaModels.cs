using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Ventas;

/// <summary>
/// Pagos del ticket según el servidor (GET /api/pos/ventas/{id}/pagos y
/// respuesta de quitar un pago, SQL 254).
/// </summary>
public sealed class PagosVentaResponse
{
    [JsonPropertyName("res")]
    public int Res { get; set; }

    [JsonPropertyName("msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("codigo")]
    public string? Codigo { get; set; }

    [JsonPropertyName("data")]
    public PagosVentaData? Data { get; set; }
}

public sealed class PagosVentaData
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("monto_pagado")]
    public decimal MontoPagado { get; set; }

    [JsonPropertyName("saldo")]
    public decimal Saldo { get; set; }

    [JsonPropertyName("pagos")]
    public List<PagoVenta> Pagos { get; set; } = new();
}

public sealed class PagoVenta
{
    [JsonPropertyName("id_pago")]
    public int IdPago { get; set; }

    [JsonPropertyName("id_forma_pago")]
    public int IdFormaPago { get; set; }

    [JsonPropertyName("forma_pago")]
    public string FormaPago { get; set; } = string.Empty;

    [JsonPropertyName("importe")]
    public decimal Importe { get; set; }

    [JsonPropertyName("referencia")]
    public string? Referencia { get; set; }

    [JsonPropertyName("autorizacion")]
    public string? Autorizacion { get; set; }

    /// <summary>Con id_forma_pago 3: "DEPOSITO" o "TRANSFERENCIA" (o vacío en pagos viejos).</summary>
    [JsonPropertyName("tipo_transferencia")]
    public string? TipoTransferencia { get; set; }

    public bool EsDeposito =>
        string.Equals(TipoTransferencia, FormasPagoPos.TipoDeposito, System.StringComparison.OrdinalIgnoreCase);

    [JsonPropertyName("estado")]
    public string Estado { get; set; } = string.Empty;

    [JsonPropertyName("se_puede_cancelar")]
    public bool SePuedeCancelar { get; set; }

    [JsonPropertyName("motivo_no_cancelable")]
    public string? MotivoNoCancelable { get; set; }

    public bool EsVigente => Estado == "APLICADO";

    public string Texto =>
        string.IsNullOrWhiteSpace(Referencia)
            ? $"{FormaPago}  ${Importe:N2}"
            : $"{FormaPago}  ${Importe:N2}  ·  {Referencia}";
}

public sealed class CancelarPagoRequest
{
    [JsonPropertyName("motivo")]
    public string Motivo { get; set; } = string.Empty;
}
