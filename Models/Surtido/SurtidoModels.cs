using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using NovaCoreESDM.Models.CobroTickets;

namespace NovaCoreESDM.Models.Surtido;

// =============================================================
// Checador de andén: se escanea la orden de surtido (SURT-<id>)
// y se marca la entrega. Bloquea copias o tickets ya entregados.
// =============================================================

public static class EstadoEntrega
{
    public const string Pendiente = "PENDIENTE";
    public const string Entregado = "ENTREGADO";
    public const string NoCobrada = "NO_COBRADA";
    public const string Cancelada = "CANCELADA";
}


public class EntregaSurtido
{
    [JsonPropertyName("fecha")]
    public string? Fecha { get; set; }

    [JsonPropertyName("usuario")]
    public string? Usuario { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    public string Texto
    {
        get
        {
            var cuando = DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
                ? f.ToString("dd/MM 'a las' HH:mm", CultureInfo.InvariantCulture)
                : Fecha ?? string.Empty;

            return string.IsNullOrWhiteSpace(Usuario) ? cuando : $"{cuando} · {Usuario}";
        }
    }
}


public class DetalleSurtido
{
    [JsonPropertyName("producto")]
    public string Producto { get; set; } = string.Empty;

    [JsonPropertyName("presentacion")]
    public string? Presentacion { get; set; }

    [JsonPropertyName("cantidad")]
    public decimal Cantidad { get; set; }

    [JsonPropertyName("ubicacion")]
    public string? Ubicacion { get; set; }

    public string TextoCantidad =>
        Cantidad == decimal.Truncate(Cantidad)
            ? Cantidad.ToString("0", CultureInfo.InvariantCulture)
            : Cantidad.ToString("0.000", CultureInfo.InvariantCulture);

    public string TextoPresentacion => (Presentacion ?? string.Empty).ToUpperInvariant();

    public bool TieneUbicacion => !string.IsNullOrWhiteSpace(Ubicacion);
}


/// <summary>GET api/pos/surtido/{codigo}.</summary>
public class ConsultaSurtido
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("folio_ticket")]
    public string? FolioTicket { get; set; }

    [JsonPropertyName("numero_pase")]
    [JsonConverter(typeof(TextoONumeroConverter))]
    public string NumeroPase { get; set; } = string.Empty;

    [JsonPropertyName("estado_venta")]
    public string? EstadoVenta { get; set; }

    [JsonPropertyName("requiere_factura")]
    public bool RequiereFactura { get; set; }

    [JsonPropertyName("cliente")]
    public string? Cliente { get; set; }

    [JsonPropertyName("alias")]
    public string? Alias { get; set; }

    [JsonPropertyName("lugar_entrega")]
    public string? LugarEntrega { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    [JsonPropertyName("fecha_venta")]
    public string? FechaVenta { get; set; }

    [JsonPropertyName("caja")]
    public CajaReferencia? Caja { get; set; }

    [JsonPropertyName("cajero")]
    public string? Cajero { get; set; }

    [JsonPropertyName("estado_entrega")]
    public string EstadoEntrega { get; set; } = Surtido.EstadoEntrega.Pendiente;

    [JsonPropertyName("entrega")]
    public EntregaSurtido? Entrega { get; set; }

    [JsonPropertyName("detalles")]
    public List<DetalleSurtido> Detalles { get; set; } = new();

    public bool EsPendiente => EstadoEntrega == Surtido.EstadoEntrega.Pendiente;
    public bool EsEntregado => EstadoEntrega == Surtido.EstadoEntrega.Entregado;
    public bool EsNoCobrada => EstadoEntrega == Surtido.EstadoEntrega.NoCobrada;
    public bool EsCancelada => EstadoEntrega == Surtido.EstadoEntrega.Cancelada;

    public string TextoTipo => RequiereFactura ? "FACTURA" : "MOSTRADOR";

    public string TextoNumero =>
        !string.IsNullOrWhiteSpace(NumeroPase) ? $"#{NumeroPase}" : FolioTicket ?? $"Venta {IdVenta}";

    public string TextoNombre =>
        !string.IsNullOrWhiteSpace(Alias) ? Alias!
        : !string.IsNullOrWhiteSpace(Cliente) ? Cliente!
        : "Público en general";

    public bool MostrarCliente =>
        !string.IsNullOrWhiteSpace(Alias) && !string.IsNullOrWhiteSpace(Cliente);

    public bool TieneLugarEntrega => !string.IsNullOrWhiteSpace(LugarEntrega);

    public bool TieneObservaciones => !string.IsNullOrWhiteSpace(Observaciones);

    public string TextoRenglones => Detalles.Count == 1 ? "1 renglón" : $"{Detalles.Count} renglones";

    public string TextoVenta =>
        string.Join(" · ", new[] { FolioTicket, Caja?.Codigo, Cajero }.Where(t => !string.IsNullOrWhiteSpace(t)));
}


/// <summary>POST api/pos/surtido/{id}/entregar.</summary>
public class EntregarSurtidoRequest
{
    [JsonPropertyName("id_caja")]
    public int? IdCaja { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }
}


/// <summary>Respuesta de entregar: en 409 YA_ENTREGADO trae la entrega anterior.</summary>
public class ResultadoEntrega
{
    [JsonPropertyName("fecha")]
    public string? Fecha { get; set; }

    [JsonPropertyName("usuario")]
    public string? Usuario { get; set; }

    [JsonPropertyName("entrega")]
    public EntregaSurtido? Entrega { get; set; }
}


/// <summary>GET api/pos/surtido/pendientes.</summary>
public class SurtidoPendiente
{
    [JsonPropertyName("id_venta")]
    public int IdVenta { get; set; }

    [JsonPropertyName("numero_pase")]
    [JsonConverter(typeof(TextoONumeroConverter))]
    public string NumeroPase { get; set; } = string.Empty;

    [JsonPropertyName("folio_ticket")]
    public string? FolioTicket { get; set; }

    [JsonPropertyName("alias")]
    public string? Alias { get; set; }

    [JsonPropertyName("cliente")]
    public string? Cliente { get; set; }

    [JsonPropertyName("lugar_entrega")]
    public string? LugarEntrega { get; set; }

    [JsonPropertyName("requiere_factura")]
    public bool RequiereFactura { get; set; }

    [JsonPropertyName("fecha_venta")]
    public string? FechaVenta { get; set; }

    [JsonPropertyName("productos")]
    public int Productos { get; set; }

    public string TextoNumero =>
        !string.IsNullOrWhiteSpace(NumeroPase) ? $"#{NumeroPase}" : FolioTicket ?? $"Venta {IdVenta}";

    public string TextoNombre =>
        !string.IsNullOrWhiteSpace(Alias) ? Alias!
        : !string.IsNullOrWhiteSpace(Cliente) ? Cliente!
        : "Público en general";

    public string TextoHora =>
        DateTime.TryParse(FechaVenta, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

    public string TextoDetalle =>
        string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(LugarEntrega) ? null : LugarEntrega,
            Productos == 1 ? "1 producto" : $"{Productos} productos",
            TextoHora
        }.Where(t => !string.IsNullOrWhiteSpace(t)));
}
