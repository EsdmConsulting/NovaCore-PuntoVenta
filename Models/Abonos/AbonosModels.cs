using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NovaCoreESDM.Models.Abonos;

// =============================================================
// Abonos a crédito en caja (F7): cliente con adeudo, estado de
// cuenta, monto FIFO o documentos elegidos, forma de pago y
// comprobante. Transferencia/cheque quedan pendientes de validar.
// =============================================================

public static class EstadoAbono
{
    public const string Aplicado = "APLICADO";
    public const string PendienteValidacion = "PENDIENTE_VALIDACION";
}


public class ClienteConAdeudo
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("nombre_comercial")] public string? NombreComercial { get; set; }
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
    [JsonPropertyName("saldo_deudor")] public decimal SaldoDeudor { get; set; }
    [JsonPropertyName("saldo_vencido")] public decimal SaldoVencido { get; set; }
    [JsonPropertyName("semaforo")] public string? Semaforo { get; set; }

    public bool TieneVencido => SaldoVencido > 0;

    public string TextoNombre =>
        string.IsNullOrWhiteSpace(NombreComercial) || NombreComercial == Nombre
            ? Nombre
            : $"{NombreComercial} · {Nombre}";

    public string TextoDetalle =>
        string.Join(" · ", new[] { Codigo, Rfc }.Where(t => !string.IsNullOrWhiteSpace(t)));
}


public class ClienteAbono
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("nombre_comercial")] public string? NombreComercial { get; set; }
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
    [JsonPropertyName("correo")] public string? Correo { get; set; }
    [JsonPropertyName("telefono")] public string? Telefono { get; set; }
}


public class CreditoCliente
{
    [JsonPropertyName("limite_credito")] public decimal LimiteCredito { get; set; }
    [JsonPropertyName("saldo_deudor")] public decimal SaldoDeudor { get; set; }
    [JsonPropertyName("saldo_vencido")] public decimal SaldoVencido { get; set; }
    [JsonPropertyName("saldo_vigente")] public decimal SaldoVigente { get; set; }
    [JsonPropertyName("disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("dias_credito")] public int? DiasCredito { get; set; }
    [JsonPropertyName("semaforo")] public string? Semaforo { get; set; }
    [JsonPropertyName("puede_vender_credito")] public bool PuedeVenderCredito { get; set; }
    [JsonPropertyName("motivos_bloqueo")] public List<string> MotivosBloqueo { get; set; } = new();
}


public class PendientesValidacion
{
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
}


/// <summary>Nota/factura pendiente. Observable: el cajero la marca y el reparto se ve en vivo.</summary>
public partial class DocumentoCredito : ObservableObject
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("tipo_documento")] public string? TipoDocumento { get; set; }
    [JsonPropertyName("folio")] public string Folio { get; set; } = string.Empty;
    [JsonPropertyName("uuid_cfdi")] public string? UuidCfdi { get; set; }
    [JsonPropertyName("metodo_pago")] public string? MetodoPago { get; set; }
    [JsonPropertyName("fecha_emision")] public string? FechaEmision { get; set; }
    [JsonPropertyName("fecha_vencimiento")] public string? FechaVencimiento { get; set; }
    [JsonPropertyName("dias_atraso")] public int DiasAtraso { get; set; }
    [JsonPropertyName("importe_total")] public decimal ImporteTotal { get; set; }
    [JsonPropertyName("saldo")] public decimal Saldo { get; set; }

    /// <summary>Saldo apartado por abonos de transferencia/cheque que esperan validación.</summary>
    [JsonPropertyName("reservado_pendiente")] public decimal ReservadoPendiente { get; set; }

    /// <summary>Lo que se puede abonar hoy a este documento.</summary>
    public decimal SaldoAbonable => Math.Max(0m, Saldo - ReservadoPendiente);

    public bool TieneReservado => ReservadoPendiente > 0;

    [JsonPropertyName("requiere_rep")] public bool RequiereRep { get; set; }
    [JsonPropertyName("abonable")] public bool Abonable { get; set; } = true;
    [JsonPropertyName("motivo_no_abonable")] public string? MotivoNoAbonable { get; set; }

    /// <summary>Selección manual (barra espaciadora).</summary>
    [ObservableProperty]
    [JsonIgnore]
    private bool _seleccionado;

    /// <summary>Lo que le toca de este abono (vista previa).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoAplicar), nameof(SeLiquida), nameof(TieneAplicacion))]
    [JsonIgnore]
    private decimal _montoAplicar;

    public bool Vencido => DiasAtraso > 0;

    public bool EsFactura => !string.IsNullOrWhiteSpace(UuidCfdi);

    public string TextoTipo => EsFactura ? $"FACTURA {MetodoPago}".Trim() : "NOTA";

    public string TextoAtraso => DiasAtraso > 0 ? $"{DiasAtraso} días de atraso" : "Al corriente";

    public string TextoFecha => Fecha(FechaEmision);

    public string TextoVence => $"Vence {Fecha(FechaVencimiento)}";

    public bool TieneAplicacion => MontoAplicar > 0;

    public bool SeLiquida => MontoAplicar > 0 && MontoAplicar >= Saldo;

    public string TextoAplicar =>
        MontoAplicar <= 0 ? string.Empty
        : SeLiquida ? $"−${MontoAplicar:N2} · liquida"
        : $"−${MontoAplicar:N2} · queda ${Saldo - ReservadoPendiente - MontoAplicar:N2}";

    public string TextoReservado => $"${ReservadoPendiente:N2} apartado por un abono por validar";

    private static string Fecha(string? texto) =>
        DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM/yy", CultureInfo.InvariantCulture)
            : texto ?? string.Empty;
}


/// <summary>GET api/pos/abonos/clientes/{id}.</summary>
public class EstadoCuentaCliente
{
    [JsonPropertyName("cliente")] public ClienteAbono? Cliente { get; set; }
    [JsonPropertyName("credito")] public CreditoCliente Credito { get; set; } = new();
    [JsonPropertyName("pendientes_validacion")] public PendientesValidacion? PendientesValidacion { get; set; }
    [JsonPropertyName("abonable_total")] public decimal? AbonableTotal { get; set; }
    [JsonPropertyName("documentos")] public List<DocumentoCredito> Documentos { get; set; } = new();
}


public class AplicacionAbono
{
    [JsonPropertyName("id_documento_credito")] public int IdDocumentoCredito { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
}


/// <summary>POST api/pos/abonos.</summary>
public class RegistrarAbonoRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("id_cliente")] public int IdCliente { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("modo")] public string Modo { get; set; } = "FIFO";

    [JsonPropertyName("aplicaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<AplicacionAbono>? Aplicaciones { get; set; }

    [JsonPropertyName("forma_pago_sat")] public string FormaPagoSat { get; set; } = "01";

    [JsonPropertyName("referencia")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Referencia { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("correo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Correo { get; set; }
}


public class DocumentoAbonado
{
    [JsonPropertyName("folio")] public string Folio { get; set; } = string.Empty;
    [JsonPropertyName("tipo_documento")] public string? TipoDocumento { get; set; }
    [JsonPropertyName("monto_aplicado")] public decimal MontoAplicado { get; set; }
    [JsonPropertyName("saldo_anterior")] public decimal SaldoAnterior { get; set; }
    [JsonPropertyName("saldo_restante")] public decimal SaldoRestante { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }

    public bool Liquidado => string.Equals(Estado, "LIQUIDADO", StringComparison.OrdinalIgnoreCase) || SaldoRestante <= 0;
}


public class RepAbono
{
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("uuid")] public string? Uuid { get; set; }
    [JsonPropertyName("serie_folio")] public string? SerieFolio { get; set; }
    [JsonPropertyName("url_verificacion")] public string? UrlVerificacion { get; set; }
    [JsonPropertyName("mensaje")] public string? Mensaje { get; set; }
    [JsonPropertyName("sugerencia")] public string? Sugerencia { get; set; }
    [JsonPropertyName("requiere_revision")] public bool RequiereRevision { get; set; }

    public bool Timbrado => string.Equals(Estado, "TIMBRADO", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(Uuid);
    public bool NoAplica => string.IsNullOrWhiteSpace(Estado) || string.Equals(Estado, "NO_APLICA", StringComparison.OrdinalIgnoreCase);
}


public class ClienteRecibo
{
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
}


/// <summary>Respuesta de registrar / consultar un abono (lo que lleva el comprobante).</summary>
public class AbonoRegistrado
{
    [JsonPropertyName("id_abono")] public int IdAbono { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("estado")] public string Estado { get; set; } = EstadoAbono.Aplicado;
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("forma_pago_sat")] public string? FormaPagoSat { get; set; }
    [JsonPropertyName("forma_pago_texto")] public string? FormaPagoTexto { get; set; }
    [JsonPropertyName("referencia")] public string? Referencia { get; set; }
    [JsonPropertyName("observaciones")] public string? Observaciones { get; set; }
    [JsonPropertyName("saldo_anterior")] public decimal SaldoAnterior { get; set; }
    [JsonPropertyName("saldo_nuevo")] public decimal SaldoNuevo { get; set; }
    [JsonPropertyName("saldo_previsto")] public decimal? SaldoPrevisto { get; set; }
    [JsonPropertyName("disponible_nuevo")] public decimal? DisponibleNuevo { get; set; }
    [JsonPropertyName("credito_liberado")] public bool CreditoLiberado { get; set; }
    [JsonPropertyName("documentos")] public List<DocumentoAbonado> Documentos { get; set; } = new();
    [JsonPropertyName("rep")] public RepAbono? Rep { get; set; }
    [JsonPropertyName("cliente")] public ClienteRecibo? Cliente { get; set; }
    [JsonPropertyName("caja")] public string? Caja { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }
    [JsonPropertyName("motivo_rechazo")] public string? MotivoRechazo { get; set; }

    public bool EsPendienteValidacion => string.Equals(Estado, EstadoAbono.PendienteValidacion, StringComparison.OrdinalIgnoreCase);

    public string TextoFolio => !string.IsNullOrWhiteSpace(Folio) ? Folio! : $"ABN-{IdAbono:00000}";
}


/// <summary>Formas de pago que acepta la caja para abonos.</summary>
public sealed record FormaPagoAbono(string Clave, string Nombre, bool RequiereReferencia, bool QuedaPendiente)
{
    public string Texto => QuedaPendiente ? $"{Clave} · {Nombre} (por validar)" : $"{Clave} · {Nombre}";

    public override string ToString() => Texto;

    public static readonly IReadOnlyList<FormaPagoAbono> Todas = new[]
    {
        new FormaPagoAbono("01", "Efectivo", false, false),
        new FormaPagoAbono("04", "Tarjeta de crédito", true, false),
        new FormaPagoAbono("28", "Tarjeta de débito", true, false),
        new FormaPagoAbono("03", "Transferencia", true, true),
        new FormaPagoAbono("02", "Cheque nominativo", true, true)
    };
}
