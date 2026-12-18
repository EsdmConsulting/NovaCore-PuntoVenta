using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Ventas;

public class RegistrarPagoResponse
{
    [JsonPropertyName("res")]
    public int Res { get; set; }

    [JsonPropertyName("msg")]
    public string? Msg { get; set; }

    /// <summary>Código de error del servidor (p. ej. AUTORIZACION_DUPLICADA).</summary>
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("data")]
    public RegistrarPagoData? Data { get; set; }
}

public class RegistrarPagoData
{
    [JsonPropertyName("id_pago")]
    public int IdPago { get; set; }

    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("folio")]
    public string Folio { get; set; }
        = string.Empty;

    [JsonPropertyName("id_forma_pago")]
    public int IdFormaPago { get; set; }

    [JsonPropertyName("forma_pago")]
    public string FormaPago { get; set; }
        = string.Empty;

    [JsonPropertyName("clave_forma_pago")]
    public string ClaveFormaPago { get; set; }
        = string.Empty;

    [JsonPropertyName("importe_aplicado")]
    public decimal ImporteAplicado { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("monto_pagado")]
    public decimal MontoPagado { get; set; }

    [JsonPropertyName("saldo")]
    public decimal Saldo { get; set; }

    [JsonPropertyName("pago_completo")]
    public bool PagoCompleto { get; set; }

    /// <summary>Pago con saldo: de quién es y cuánto le queda.</summary>
    [JsonPropertyName("saldo_cliente")]
    public SaldoClientePago? SaldoCliente { get; set; }
}

public class SaldoClientePago
{
    [JsonPropertyName("id_cliente")] public int IdCliente { get; set; }
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
    [JsonPropertyName("saldo_anterior")] public decimal SaldoAnterior { get; set; }
    [JsonPropertyName("saldo_nuevo")] public decimal SaldoNuevo { get; set; }
}

/// <summary>POST api/pos/ventas/{id}/pagos/saldo.</summary>
public class PagoSaldoRequest
{
    [JsonPropertyName("uuid_operacion")]
    public string UuidOperacion { get; set; } = string.Empty;

    [JsonPropertyName("id_cliente")]
    public int IdCliente { get; set; }

    [JsonPropertyName("importe")]
    public decimal Importe { get; set; }
}