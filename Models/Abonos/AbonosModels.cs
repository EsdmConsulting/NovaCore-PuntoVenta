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

    /// <summary>false = sin crédito activo: sus abonos van a Abono a monedero.</summary>
    [JsonPropertyName("tiene_linea")] public bool? TieneLinea { get; set; }

    [JsonPropertyName("tiene_credito_activo")] public bool? TieneCreditoActivo { get; set; }
    [JsonPropertyName("puede_abonar_credito")] public bool? PuedeAbonarCredito { get; set; }

    /// <summary>No puede abonar a crédito (sin crédito activo ni deuda abonable): va a Abono a monedero.</summary>
    public bool SinCreditoActivo => (PuedeAbonarCredito ?? TieneLinea) == false;

    public bool TieneVencido => SaldoVencido > 0;

    public string Iniciales
    {
        get
        {
            var nombre = string.IsNullOrWhiteSpace(NombreComercial) ? Nombre : NombreComercial!;
            var partes = nombre.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(p => char.IsLetterOrDigit(p[0])).ToArray();
            return partes.Length switch
            {
                0 => "?",
                1 => partes[0][..1].ToUpperInvariant(),
                _ => (partes[0][..1] + partes[1][..1]).ToUpperInvariant()
            };
        }
    }

    /// <summary>Color del semáforo: rojo con vencido, ámbar si lo pide el servidor, verde al corriente.</summary>
    public string ColorSemaforo => (Semaforo ?? string.Empty).ToUpperInvariant() switch
    {
        "ROJO" => "#DC2626",
        "AMARILLO" => "#F59E0B",
        _ => TieneVencido ? "#DC2626" : "#16A34A"
    };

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

    /// <summary>Línea activa (estado 1).</summary>
    [JsonPropertyName("tiene_credito_activo")] public bool? TieneCreditoActivo { get; set; }

    /// <summary>
    /// true con crédito activo, o con la línea suspendida/vencida mientras tenga
    /// deuda abonable (entonces el tope es abonable_total, sin saldo a favor).
    /// </summary>
    [JsonPropertyName("puede_abonar_credito")] public bool? PuedeAbonarCredito { get; set; }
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

    // Saldo a favor (solo si el servidor ya lo maneja; si no, quedan en 0/null).
    [JsonPropertyName("tiene_linea")] public bool? TieneLinea { get; set; }
    [JsonPropertyName("saldo_favor")] public decimal SaldoFavor { get; set; }
    [JsonPropertyName("saldo_favor_pendiente")] public decimal SaldoFavorPendiente { get; set; }
    [JsonPropertyName("aviso")] public string? Aviso { get; set; }
}


/// <summary>Movimiento del saldo a favor del cliente (últimos 10).</summary>
public class MovimientoSaldoFavor
{
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("tipo")] public string? Tipo { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("descripcion")] public string? Descripcion { get; set; }

    /// <summary>ENTRADA y REVERSA suman; USO y DEVOLUCION restan.</summary>
    public bool Suma => Tipo is "ENTRADA" or "REVERSA";

    public string TextoMonto => (Suma ? "+" : "−") + $"${Monto:N2}";

    public string TextoFecha =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM/yy HH:mm", CultureInfo.InvariantCulture)
            : Fecha ?? string.Empty;

    public string TextoDetalle =>
        string.Join(" · ", new[] { Descripcion, Folio }.Where(t => !string.IsNullOrWhiteSpace(t)));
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
    [JsonPropertyName("movimientos_saldo_favor")] public List<MovimientoSaldoFavor> MovimientosSaldoFavor { get; set; } = new();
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

    /// <summary>Con 03: "DEPOSITO" o "TRANSFERENCIA". Solo se envía si hay.</summary>
    [JsonPropertyName("tipo_transferencia")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TipoTransferencia { get; set; }

    [JsonPropertyName("referencia")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Referencia { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("correo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Correo { get; set; }

    /// <summary>El cliente pidió factura: alguien se comunicará con él para entregarla (el servidor lo ignora si no lo guarda).</summary>
    [JsonPropertyName("requiere_factura")] public bool RequiereFactura { get; set; }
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

    /// <summary>Cheque/transferencia (o varias cuentas bancarias): lo emite Facturación.</summary>
    public bool EnRevision => RequiereRevision || string.Equals(Estado, "REVISION", StringComparison.OrdinalIgnoreCase);
}


public class ClienteRecibo
{
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
}


/// <summary>Respuesta de registrar / consultar un abono (lo que lleva el comprobante).</summary>
public class AbonoRegistrado
{
    /// <summary>Se marcó en la caja que el cliente requiere factura (se imprime en el comprobante).</summary>
    [JsonPropertyName("requiere_factura")] public bool RequiereFactura { get; set; }

    [JsonPropertyName("id_abono")] public int IdAbono { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("estado")] public string Estado { get; set; } = EstadoAbono.Aplicado;
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("forma_pago_sat")] public string? FormaPagoSat { get; set; }
    [JsonPropertyName("forma_pago_texto")] public string? FormaPagoTexto { get; set; }
    [JsonPropertyName("tipo_transferencia")] public string? TipoTransferencia { get; set; }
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

    // Abono mayor a la deuda: lo que va a documentos y lo que queda a favor.
    [JsonPropertyName("monto_aplicado_documentos")] public decimal? MontoAplicadoDocumentos { get; set; }
    [JsonPropertyName("monto_saldo_favor")] public decimal MontoSaldoFavor { get; set; }
    [JsonPropertyName("saldo_favor_anterior")] public decimal? SaldoFavorAnterior { get; set; }
    [JsonPropertyName("saldo_favor_nuevo")] public decimal? SaldoFavorNuevo { get; set; }
    [JsonPropertyName("mensaje")] public string? Mensaje { get; set; }

    public bool GeneraSaldoFavor => MontoSaldoFavor > 0;

    /// <summary>Lo que se aplicó a la deuda (si el servidor no lo manda: monto − saldo a favor).</summary>
    public decimal AplicadoDeuda => MontoAplicadoDocumentos ?? Math.Max(0m, Monto - MontoSaldoFavor);

    public bool EsPendienteValidacion => string.Equals(Estado, EstadoAbono.PendienteValidacion, StringComparison.OrdinalIgnoreCase);

    public string TextoFolio => !string.IsNullOrWhiteSpace(Folio) ? Folio! : $"ABN-{IdAbono:00000}";

    public string TextoHora =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("HH:mm", CultureInfo.InvariantCulture)
            : string.Empty;

    public string TextoEstado => Estado switch
    {
        EstadoAbono.PendienteValidacion => "Por validar",
        "RECHAZADO" => "Rechazado",
        "CONCILIADO" => "Conciliado",
        _ => "Aplicado"
    };

    public string ColorEstado => Estado switch
    {
        EstadoAbono.PendienteValidacion => "#B45309",
        "RECHAZADO" => "#B91C1C",
        _ => "#0B6B33"
    };
}


/// <summary>Formas de pago que acepta la caja para abonos.</summary>
public sealed record FormaPagoAbono(string Clave, string Nombre, bool RequiereReferencia, bool QuedaPendiente, string? TipoTransferencia = null)
{
    /// <summary>Depósito bancario: clave SAT 03 con tipo_transferencia DEPOSITO.</summary>
    public bool EsDeposito => TipoTransferencia == NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito;

    /// <summary>Ícono de la tarjeta de selección.</summary>
    public string Icono => EsDeposito ? IconoDeposito : Clave switch
    {
        "01" => "M11.8 10.9c-2.27-.59-3-1.2-3-2.15 0-1.09 1.01-1.85 2.7-1.85 1.78 0 2.44.85 2.5 2.1h2.21c-.07-1.72-1.12-3.3-3.21-3.81V3h-3v2.16c-1.94.42-3.5 1.68-3.5 3.61 0 2.31 1.91 3.46 4.7 4.13 2.5.6 3 1.48 3 2.41 0 .69-.49 1.79-2.7 1.79-2.06 0-2.87-.92-2.98-2.1h-2.2c.12 2.19 1.76 3.42 3.68 3.83V21h3v-2.15c1.95-.37 3.5-1.5 3.5-3.55 0-2.84-2.43-3.81-4.7-4.4z",
        "04" or "28" => "M20 4H4c-1.11 0-1.99.89-1.99 2L2 18c0 1.11.89 2 2 2h16c1.11 0 2-.89 2-2V6c0-1.11-.89-2-2-2zm0 14H4v-6h16v6zm0-10H4V6h16v2z",
        "03" => "M4 10h3v7H4zm6.5 0h3v7h-3zM2 19h20v3H2zm15-9h3v7h-3zm-5-9L2 6v2h20V6z",
        _ => "M14 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z"
    };

    internal const string IconoDeposito = "M11.8 10.9c-2.27-.59-3-1.2-3-2.15 0-1.09 1.01-1.85 2.7-1.85 1.78 0 2.44.85 2.5 2.1h2.21c-.07-1.72-1.12-3.3-3.21-3.81V3h-3v2.16c-1.94.42-3.5 1.68-3.5 3.61 0 2.31 1.91 3.46 4.7 4.13 2.5.6 3 1.48 3 2.41 0 .69-.49 1.79-2.7 1.79-2.06 0-2.87-.92-2.98-2.1h-2.2c.12 2.19 1.76 3.42 3.68 3.83V21h3v-2.15c1.95-.37 3.5-1.5 3.5-3.55 0-2.84-2.43-3.81-4.7-4.4z";

    public string NombreCorto => EsDeposito ? "Depósito" : Clave switch
    {
        "04" => "T. crédito",
        "28" => "T. débito",
        "03" => "Transferencia",
        "02" => "Cheque",
        _ => "Efectivo"
    };

    public string Etiqueta => QuedaPendiente ? "por validar" : "al momento";

    public string Texto => QuedaPendiente ? $"{Clave} · {Nombre} (por validar)" : $"{Clave} · {Nombre}";

    public override string ToString() => Texto;

    public static readonly IReadOnlyList<FormaPagoAbono> Todas = new[]
    {
        // Todas se aplican al momento: Crédito ya no valida transferencias,
        // cheques ni depósitos (31/12/2026). El estado real lo manda el servidor.
        new FormaPagoAbono("01", "Efectivo", false, false),
        new FormaPagoAbono("04", "Tarjeta de crédito", true, false),
        new FormaPagoAbono("28", "Tarjeta de débito", true, false),
        new FormaPagoAbono("03", "Transferencia", true, false, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoTransferencia),
        new FormaPagoAbono("02", "Cheque nominativo", true, false),
        new FormaPagoAbono("03", "Depósito bancario", true, false, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito)
    };
}
