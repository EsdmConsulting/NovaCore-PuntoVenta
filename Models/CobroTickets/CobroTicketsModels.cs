using System.Linq;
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

    // Impresión automática en caja (SQL 234): vienen fuera de «data».
    [JsonPropertyName("disponible")]
    public bool? Disponible { get; set; }

    [JsonPropertyName("marcado")]
    public bool? Marcado { get; set; }

    [JsonPropertyName("liberado")]
    public bool? Liberado { get; set; }

    /// <summary>
    /// true = no hubo respuesta definitiva (red, tiempo agotado, error del
    /// servidor): no se sabe si la operación quedó registrada.
    /// </summary>
    [JsonIgnore]
    public bool SinConfirmar { get; set; }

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

    // ---- Datos del pedido (mayoreo). Todos opcionales: un servidor
    // anterior los ignora y el envío funciona igual. ----

    [JsonPropertyName("requiere_factura")]
    public bool RequiereFactura { get; set; }

    [JsonPropertyName("id_cliente")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdCliente { get; set; }

    [JsonPropertyName("alias")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Alias { get; set; }

    [JsonPropertyName("lugar_entrega")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LugarEntrega { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("telefono")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Telefono { get; set; }

    [JsonPropertyName("correo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Correo { get; set; }

    // ---- Clientes de mostrador (tabla aparte por unidad operativa, no
    // tm_clientes). Un servidor sin la tabla los ignora. ----

    /// <summary>El que se eligió de la lista (null = escrito a mano).</summary>
    [JsonPropertyName("id_cliente_mostrador")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdClienteMostrador { get; set; }

    /// <summary>true en Mostrador con nombre: el servidor lo guarda o actualiza.</summary>
    [JsonPropertyName("guardar_cliente_mostrador")]
    public bool GuardarClienteMostrador { get; set; }
}


/// <summary>
/// Cliente de mostrador: quien compra sin factura y deja sus datos. Se
/// guarda por unidad operativa para rellenarlo solo la próxima vez. No es
/// cliente de Grupo Luis Fer (no está en tm_clientes).
/// </summary>
public class ClienteMostrador
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("telefono")] public string? Telefono { get; set; }
    [JsonPropertyName("correo")] public string? Correo { get; set; }
    [JsonPropertyName("lugar_entrega")] public string? LugarEntrega { get; set; }
    [JsonPropertyName("veces")] public int Veces { get; set; }
    [JsonPropertyName("ultima_visita")] public string? UltimaVisita { get; set; }

    public string TextoDetalle
    {
        get
        {
            var partes = new System.Collections.Generic.List<string>();
            if (!string.IsNullOrWhiteSpace(Telefono)) partes.Add(Telefono!);
            if (!string.IsNullOrWhiteSpace(LugarEntrega)) partes.Add(LugarEntrega!);
            if (Veces > 1) partes.Add($"{Veces} visitas");
            if (System.DateTime.TryParse(UltimaVisita, out var f)) partes.Add("última " + f.ToString("dd/MM/yy"));
            return partes.Count == 0 ? "Cliente de mostrador" : string.Join(" · ", partes);
        }
    }
}


/// <summary>Lo que captura la ventana de envío (F6) además de la caja.</summary>
public class DatosPedidoEnvio
{
    public bool RequiereFactura { get; set; }

    /// <summary>Cliente fiscal (con factura) o el que ya traía la venta.</summary>
    public NovaCoreESDM.Models.Clientes.ClientePos? Cliente { get; set; }

    public string Alias { get; set; } = string.Empty;
    public string LugarEntrega { get; set; } = string.Empty;
    public string Observaciones { get; set; } = string.Empty;
    public string Telefono { get; set; } = string.Empty;
    public string Correo { get; set; } = string.Empty;

    /// <summary>Cliente de mostrador elegido de la lista (0 = nuevo o ninguno).</summary>
    public int IdClienteMostrador { get; set; }

    private static string? Nulo(string texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    public void LlenarRequest(EnviarVentaRequest request)
    {
        request.RequiereFactura = RequiereFactura;
        request.IdCliente = Cliente?.Id > 0 ? Cliente.Id : null;
        request.Alias = Nulo(Alias);
        request.LugarEntrega = Nulo(LugarEntrega);
        request.Observaciones = Nulo(Observaciones);
        request.Telefono = Nulo(Telefono);
        request.Correo = Nulo(Correo);

        // Sin factura y con nombre: se guarda como cliente de mostrador.
        request.GuardarClienteMostrador = !RequiereFactura && Nulo(Alias) is not null;
        request.IdClienteMostrador =
            request.GuardarClienteMostrador && IdClienteMostrador > 0 ? IdClienteMostrador : null;
    }
}


/// <summary>
/// Datos del envío de una venta (objeto "envio" de ventas/{id} y de
/// cancelaciones/{id}). Con ellos se imprime el ticket de surtido.
/// </summary>
public class EnvioVenta
{
    [JsonPropertyName("numero_pase")]
    [JsonConverter(typeof(TextoONumeroConverter))]
    public string NumeroPase { get; set; } = string.Empty;

    [JsonPropertyName("codigo_pase")]
    public string? CodigoPase { get; set; }

    [JsonPropertyName("fecha_envio")]
    public string? FechaEnvio { get; set; }

    [JsonPropertyName("caja_origen")]
    public CajaReferencia? CajaOrigen { get; set; }

    [JsonPropertyName("vendedor")]
    public string? Vendedor { get; set; }

    [JsonPropertyName("cliente")]
    public string? Cliente { get; set; }

    [JsonPropertyName("requiere_factura")]
    public bool RequiereFactura { get; set; }

    [JsonPropertyName("alias")]
    public string? Alias { get; set; }

    [JsonPropertyName("lugar_entrega")]
    public string? LugarEntrega { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    [JsonPropertyName("telefono")]
    public string? Telefono { get; set; }

    [JsonPropertyName("correo")]
    public string? Correo { get; set; }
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

    // Pedido por anticipado (SQL 235).
    [JsonPropertyName("cliente_referencia")]
    public string? ClienteReferencia { get; set; }

    [JsonPropertyName("vendedor")]
    public string? Vendedor { get; set; }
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

    [JsonPropertyName("requiere_factura")]
    public bool RequiereFactura { get; set; }

    [JsonPropertyName("alias")]
    public string? Alias { get; set; }

    [JsonPropertyName("lugar_entrega")]
    public string? LugarEntrega { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    [JsonPropertyName("telefono")]
    public string? Telefono { get; set; }

    [JsonPropertyName("correo")]
    public string? Correo { get; set; }

    [JsonPropertyName("cliente_rfc")]
    public string? ClienteRfc { get; set; }

    /// <summary>Segundos para que venza el apartado (null = no vence).</summary>
    [JsonPropertyName("vence_en_segundos")]
    public int? VenceEnSegundos { get; set; }

    /// <summary>Momento en que se leyó de la lista (para la cuenta regresiva).</summary>
    [JsonIgnore]
    public DateTime LeidoEn { get; set; } = DateTime.Now;

    private int? SegundosRestantes =>
        VenceEnSegundos is null ? null : VenceEnSegundos.Value - (int)(DateTime.Now - LeidoEn).TotalSeconds;

    public bool TieneVencimiento => VenceEnSegundos is not null && !EnCobro;

    /// <summary>Faltan 5 minutos o menos.</summary>
    public bool VencePronto => TieneVencimiento && SegundosRestantes <= 300;

    public bool VenceHolgado => TieneVencimiento && !VencePronto;

    public string TextoVence =>
        SegundosRestantes switch
        {
            null => string.Empty,
            <= 0 => "Vencido",
            < 60 => "Vence en menos de 1 min",
            var s => $"Vence en {(s.Value + 59) / 60} min"
        };

    public string TextoTipo => RequiereFactura ? "FACTURA" : "MOSTRADOR";

    // Pedido por anticipado (SQL 235): sin caja destino, lo cobra cualquier caja.
    [JsonPropertyName("tipo")]
    public string? Tipo { get; set; }

    [JsonPropertyName("cliente_referencia")]
    public string? ClienteReferencia { get; set; }

    public bool EsPedido => string.Equals(Tipo, "PEDIDO_ANTICIPADO", StringComparison.OrdinalIgnoreCase);

    public string TextoEtiquetaNumero => EsPedido ? "PEDIDO" : "PASE";

    public bool EsMostrador => !RequiereFactura;

    /// <summary>Alias si lo capturaron; si no, el cliente.</summary>
    public string TextoNombre =>
        EsPedido && !string.IsNullOrWhiteSpace(ClienteReferencia) ? ClienteReferencia!.Trim()
        : !string.IsNullOrWhiteSpace(Alias) ? Alias!.Trim() : TextoCliente;

    public bool TieneLugarEntrega => !string.IsNullOrWhiteSpace(LugarEntrega);

    public bool TieneObservaciones => !string.IsNullOrWhiteSpace(Observaciones);

    /// <summary>Datos del envío para el ticket de surtido (si el servidor no manda "envio").</summary>
    public EnvioVenta ComoEnvio() => new()
    {
        NumeroPase = NumeroPase,
        CodigoPase = CodigoPase,
        FechaEnvio = FechaEnvio,
        CajaOrigen = CajaOrigen,
        Vendedor = Vendedor,
        Cliente = Cliente,
        RequiereFactura = RequiereFactura,
        Alias = Alias,
        LugarEntrega = LugarEntrega,
        Observaciones = Observaciones,
        Telefono = Telefono,
        Correo = Correo
    };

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
    // Para el pase que imprime la caja (como SAN: «661 PEPITA… 1 KG X $165.00=»).
    [JsonPropertyName("codigo")]
    public string? Codigo { get; set; }

    [JsonPropertyName("unidad_medida")]
    public string? UnidadMedida { get; set; }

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


/// <summary>POST api/pos/ventas/{id}/impreso-caja.</summary>
public class ImpresoCajaRequest
{
    [JsonPropertyName("id_caja")]
    public int IdCaja { get; set; }

    [JsonPropertyName("accion")]
    public string Accion { get; set; } = "marcar";
}



/// <summary>POST api/pos/ventas/{id}/pedido-anticipado (SQL 235).</summary>
public class PedidoAnticipadoRequest
{
    [JsonPropertyName("cliente_referencia")]
    public string ClienteReferencia { get; set; } = string.Empty;

    [JsonPropertyName("telefono")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Telefono { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("id_cliente")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdCliente { get; set; }
}



// =============================================================
// NOTAS ENVIADAS POR ESTA CAJA (regresar a editar)
// =============================================================

public class RegresarNotaRequest
{
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }

    [JsonPropertyName("motivo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Motivo { get; set; }

    [JsonPropertyName("abrir")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Abrir { get; set; }

    [JsonPropertyName("id_turno")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdTurno { get; set; }
}


public class NotaRegresada
{
    [JsonPropertyName("id_venta")] public int IdVenta { get; set; }
    [JsonPropertyName("numero_pase")] public string? NumeroPase { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("abierta")] public bool Abierta { get; set; }

    // 409 VENTA_EN_CURSO: la venta de esta caja que no deja abrir la nota.
    [JsonPropertyName("id_venta_en_curso")] public int? IdVentaEnCurso { get; set; }
    [JsonPropertyName("folio")] public string? FolioEnCurso { get; set; }
}


/// <summary>Una nota que envió esta caja (GET ventas/mis-envios).</summary>
public class MiEnvio
{
    [JsonPropertyName("id_venta")] public int IdVenta { get; set; }
    [JsonPropertyName("numero_pase")] public string? NumeroPase { get; set; }
    [JsonPropertyName("codigo_pase")] public string? CodigoPase { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("editable")] public bool EditableServidor { get; set; }

    /// <summary>Ya está abierta en esta caja (se está editando): no se vuelve a abrir.</summary>
    [JsonPropertyName("en_edicion")] public bool EnEdicion { get; set; }

    [JsonPropertyName("cobrada")] public bool Cobrada { get; set; }

    [JsonPropertyName("motivo_cancela")] public string? MotivoCancela { get; set; }

    // [JsonIgnore]: «Editable» y «editable» chocaban al leer el JSON (sin
    // distinguir mayúsculas) y la ventana se cerraba con error.
    [JsonIgnore]
    public bool Editable => EditableServidor && !EnEdicion;
    [JsonPropertyName("caja_destino")] public CajaReferencia? CajaDestino { get; set; }
    [JsonPropertyName("tipo")] public string? Tipo { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("productos")] public int Productos { get; set; }
    [JsonPropertyName("fecha_envio")] public string? FechaEnvio { get; set; }
    [JsonPropertyName("vence_en_segundos")] public int? VenceEnSegundos { get; set; }
    [JsonPropertyName("fecha_regresa")] public string? FechaRegresa { get; set; }
    [JsonPropertyName("regresada_desde")] public string? RegresadaDesde { get; set; }
    [JsonPropertyName("motivo_regresa")] public string? MotivoRegresa { get; set; }
    [JsonPropertyName("usuario_regresa")] public string? UsuarioRegresa { get; set; }
    [JsonPropertyName("cliente")] public string? Cliente { get; set; }
    [JsonPropertyName("alias")] public string? Alias { get; set; }

    public bool EsRegresada => string.Equals(Estado, "REGRESADA", System.StringComparison.OrdinalIgnoreCase);

    public string TextoEstado => EnEdicion ? "Abierta en esta caja para editar" : (Estado ?? string.Empty).ToUpperInvariant() switch
    {
        "ENVIADA" => "En espera de cobro",
        "EN_COBRO" or "TOMADA" => "La caja la está cobrando",
        "REGRESADA" => "Regresada: lista para editar",
        "CANCELADA" => "Cancelada",
        "FINALIZADA" or "COBRADA" => "Cobrada",
        var e => e
    };

    public Avalonia.Media.IBrush ColorEstado => Avalonia.Media.Brush.Parse(
        EnEdicion ? "#0B6B33" : (Estado ?? string.Empty).ToUpperInvariant() switch
        {
            "ENVIADA" => "#1E4F8A",
            "EN_COBRO" or "TOMADA" => "#B45309",
            "REGRESADA" => "#0B6B33",
            _ => "#64748B"
        });

    /// <summary>«A CJ-B14-MAE-01 · 10:45 · 3 productos».</summary>
    public string TextoDetalle =>
        string.Join(" · ", new[] { TextoDestino, TextoHora, $"{Productos} productos" }
            .Where(t => !string.IsNullOrWhiteSpace(t)));

    public string TextoDestino =>
        CajaDestino is null ? "Pedido por anticipado" : $"A {CajaDestino.Codigo}";

    public string TextoHora =>
        System.DateTime.TryParse(FechaEnvio, out var f) ? f.ToString("HH:mm") : string.Empty;

    public string TextoCliente =>
        !string.IsNullOrWhiteSpace(Alias) ? Alias! : Cliente ?? string.Empty;
}
