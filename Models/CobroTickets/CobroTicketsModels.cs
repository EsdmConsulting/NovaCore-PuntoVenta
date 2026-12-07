using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.CobroTickets;

// =============================================================
// Cajas que solo venden: envían el ticket a otra caja de la misma
// sucursal (normal y con turno abierto) para que lo cobre.
// =============================================================

/// <summary>{res, msg, codigo, data} genérico de estos endpoints.</summary>
public class RespuestaCobroTickets<T>
{
    [JsonPropertyName("res")]
    public int Res { get; set; }

    [JsonPropertyName("msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("codigo")]
    public string? Codigo { get; set; }

    [JsonPropertyName("data")]
    public T? Data { get; set; }

    public bool Ok => Res == 1;
}


/// <summary>Caja a la que se puede enviar (GET api/pos/cajas/cobro).</summary>
public class CajaCobro
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("codigo")]
    public string Codigo { get; set; } = string.Empty;

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("cajero")]
    public string? Cajero { get; set; }

    [JsonPropertyName("pendientes")]
    public int Pendientes { get; set; }

    public string TextoPendientes =>
        Pendientes switch
        {
            0 => "Sin tickets en espera",
            1 => "1 ticket en espera",
            _ => $"{Pendientes} tickets en espera"
        };

    public string TextoCajero =>
        string.IsNullOrWhiteSpace(Cajero) ? "Turno abierto" : Cajero!;

    /// <summary>Fila corta: 0 verde, 1–2 ámbar, 3 o más rojo.</summary>
    public bool FilaLibre => Pendientes == 0;

    public bool FilaMedia => Pendientes is 1 or 2;

    public bool FilaLarga => Pendientes >= 3;

    /// <summary>La de menos fila (la ventana la marca como sugerida).</summary>
    public bool EsSugerida { get; set; }
}


public class CajaReferencia
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("codigo")]
    public string Codigo { get; set; } = string.Empty;

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    public string Texto =>
        string.IsNullOrWhiteSpace(Nombre) ? Codigo : $"{Codigo} · {Nombre}";
}


/// <summary>POST api/pos/ventas/{id}/enviar.</summary>
public class EnviarVentaRequest
{
    [JsonPropertyName("id_caja_destino")]
    public int IdCajaDestino { get; set; }
}


public class VentaEnviada
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("numero_pase")]
    [JsonConverter(typeof(TextoONumeroConverter))]
    public string NumeroPase { get; set; } = string.Empty;

    [JsonPropertyName("codigo_pase")]
    public string CodigoPase { get; set; } = string.Empty;

    [JsonPropertyName("caja_destino")]
    public CajaReferencia? CajaDestino { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("productos")]
    public int Productos { get; set; }

    [JsonPropertyName("fecha_envio")]
    public string? FechaEnvio { get; set; }
}


/// <summary>Ticket en espera de cobro (GET api/pos/ventas/enviadas).</summary>
public class TicketEnviado
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("numero_pase")]
    [JsonConverter(typeof(TextoONumeroConverter))]
    public string NumeroPase { get; set; } = string.Empty;

    [JsonPropertyName("codigo_pase")]
    public string CodigoPase { get; set; } = string.Empty;

    [JsonPropertyName("caja_origen")]
    public CajaReferencia? CajaOrigen { get; set; }

    [JsonPropertyName("vendedor")]
    public string? Vendedor { get; set; }

    [JsonPropertyName("cliente")]
    public string? Cliente { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("productos")]
    public int Productos { get; set; }

    [JsonPropertyName("fecha_envio")]
    public string? FechaEnvio { get; set; }

    /// <summary>Quedó a medio cobrar (se cerró la app): se puede volver a cobrar.</summary>
    [JsonPropertyName("en_cobro")]
    public bool EnCobro { get; set; }

    /// <summary>Renglones del ticket (para verlo antes de tomarlo).</summary>
    [JsonPropertyName("detalles")]
    public List<DetalleTicketEnviado> Detalles { get; set; } = new();

    public bool TieneDetalles => Detalles.Count > 0;

    public string TextoFecha =>
        System.DateTime.TryParse(FechaEnvio, out var fecha)
            ? fecha.ToString("dd/MM/yyyy HH:mm")
            : FechaEnvio ?? string.Empty;

    public string TextoOrigen =>
        CajaOrigen is null ? string.Empty : $"De {CajaOrigen.Texto}";

    public string TextoVendedor =>
        string.IsNullOrWhiteSpace(Vendedor) ? string.Empty : $"Vendió: {Vendedor}";

    public string TextoCliente =>
        string.IsNullOrWhiteSpace(Cliente) ? "Público en general" : Cliente!;

    public string TextoProductos =>
        Productos == 1 ? "1 producto" : $"{Productos} productos";

    /// <summary>«10:42» si la fecha viene completa.</summary>
    public string TextoHora =>
        System.DateTime.TryParse(FechaEnvio, out var fecha)
            ? fecha.ToString("HH:mm")
            : FechaEnvio ?? string.Empty;
}


public class DetalleTicketEnviado
{
    [JsonPropertyName("producto")]
    public string Producto { get; set; } = string.Empty;

    [JsonPropertyName("presentacion")]
    public string? Presentacion { get; set; }

    [JsonPropertyName("cantidad")]
    public decimal Cantidad { get; set; }

    [JsonPropertyName("precio_unitario")]
    public decimal PrecioUnitario { get; set; }

    [JsonPropertyName("importe")]
    public decimal Importe { get; set; }

    [JsonPropertyName("tipo_precio")]
    public string? TipoPrecio { get; set; }

    /// <summary>«2 × $12.00» (con 3 decimales si va por peso).</summary>
    public string TextoCantidad =>
        (Cantidad == decimal.Truncate(Cantidad)
            ? Cantidad.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : Cantidad.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)) +
        // «producto» ya trae la presentación («… - Kilogramo»): no se repite.
        $" × ${PrecioUnitario:N2}";
}


/// <summary>POST api/pos/ventas/{id}/tomar (id_venta en la ruta, o codigo_pase escaneado).</summary>
public class TomarVentaRequest
{
    [JsonPropertyName("id_caja")]
    public int IdCaja { get; set; }

    [JsonPropertyName("id_turno")]
    public int IdTurno { get; set; }

    [JsonPropertyName("codigo_pase")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? CodigoPase { get; set; }

    /// <summary>"cobro" = se cobra aparte, sin tocar la venta del carrito.</summary>
    [JsonPropertyName("modo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Modo { get; set; }
}


public class DevolverVentaRequest
{
    [JsonPropertyName("id_caja")]
    public int IdCaja { get; set; }
}


public class VentaTomada
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }
}


/// <summary>POST api/pos/ventas/{id}/cancelar-envio.</summary>
public class CancelarEnvioRequest
{
    [JsonPropertyName("motivo")]
    public string Motivo { get; set; } = string.Empty;

    [JsonPropertyName("id_caja")]
    public int IdCaja { get; set; }

    [JsonPropertyName("id_turno")]
    public int IdTurno { get; set; }

    /// <summary>Encargado que autorizó, si el servidor lo pide (misma regla que cancelar venta).</summary>
    [JsonPropertyName("id_usuario_autoriza")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdUsuarioAutoriza { get; set; }
}


/// <summary>El servidor manda el número de pase como número (1) o texto ("1").</summary>
public sealed class TextoONumeroConverter : JsonConverter<string>
{
    public override string Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => reader.GetString() ?? string.Empty,
            JsonTokenType.Number => reader.TryGetInt64(out var entero)
                ? entero.ToString(System.Globalization.CultureInfo.InvariantCulture)
                : reader.GetDecimal().ToString(System.Globalization.CultureInfo.InvariantCulture),
            JsonTokenType.Null => string.Empty,
            _ => throw new JsonException("numero_pase con formato inesperado")
        };

    public override void Write(Utf8JsonWriter writer, string value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
