using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Saldos;

// =============================================================
// SALDOS (monedero del cliente): el cliente deja dinero en caja
// y después paga sus compras con la forma de pago «Saldo».
// Separado del crédito: no toca su línea ni su deuda.
// =============================================================

public static class EstadoDepositoSaldo
{
    public const string Aplicado = "APLICADO";
    public const string PendienteValidacion = "PENDIENTE_VALIDACION";
}


/// <summary>Renglón de la búsqueda (GET api/pos/saldos/clientes?q=).</summary>
public class ClienteSaldo
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("nombre_comercial")] public string? NombreComercial { get; set; }
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
    [JsonPropertyName("telefono")] public string? Telefono { get; set; }
    [JsonPropertyName("correo")] public string? Correo { get; set; }
    [JsonPropertyName("saldo")] public decimal Saldo { get; set; }
    [JsonPropertyName("saldo_pendiente")] public decimal SaldoPendiente { get; set; }
    [JsonPropertyName("tiene_credito_activo")] public bool? TieneCreditoActivo { get; set; }

    public bool TieneSaldo => Saldo > 0;
    public bool TienePendiente => SaldoPendiente > 0;
    public string TextoPendiente => TienePendiente ? $"+${SaldoPendiente:N2} por validar" : string.Empty;
    public bool SinSaldo => Saldo <= 0;

    /// <summary>Con crédito activo sus abonos van a Abono a crédito (F7).</summary>
    public bool ConCreditoActivo => TieneCreditoActivo == true;

    public string TextoNombre =>
        string.IsNullOrWhiteSpace(NombreComercial) || NombreComercial == Nombre
            ? Nombre
            : $"{NombreComercial} · {Nombre}";

    public string TextoDetalle =>
        string.Join(" · ", new[] { Codigo, Rfc, Telefono }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public string TextoSaldo => TieneSaldo ? $"${Saldo:N2}" : "Sin saldo";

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
}


/// <summary>GET api/pos/saldos/clientes/{id}.</summary>
public class EstadoSaldoCliente
{
    [JsonPropertyName("cliente")] public ClienteSaldo? Cliente { get; set; }

    /// <summary>Lo que puede usar hoy.</summary>
    [JsonPropertyName("saldo")] public decimal Saldo { get; set; }

    /// <summary>Depósitos por transferencia/cheque que todavía no se validan (no se pueden usar).</summary>
    [JsonPropertyName("saldo_pendiente")] public decimal SaldoPendiente { get; set; }

    [JsonPropertyName("movimientos")] public List<MovimientoSaldo> Movimientos { get; set; } = new();

    /// <summary>true = el cliente tiene crédito activo: sus abonos van a Abono a crédito (null = servidor anterior).</summary>
    [JsonPropertyName("tiene_credito_activo")] public bool? TieneCreditoActivo { get; set; }
}


public class MovimientoSaldo
{
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }

    /// <summary>DEPOSITO | USO | DEVOLUCION | REVERSA.</summary>
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = string.Empty;

    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("saldo_despues")] public decimal? SaldoDespues { get; set; }
    [JsonPropertyName("descripcion")] public string? Descripcion { get; set; }
    [JsonPropertyName("caja")] public string? Caja { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }

    private string TipoNormal => (Tipo ?? string.Empty).ToUpperInvariant();

    /// <summary>Entra dinero al saldo (depósito, o compra cancelada que regresa).</summary>
    public bool EsEntrada => TipoNormal is "DEPOSITO" or "REVERSA";

    public bool EsPendiente => string.Equals(Estado, EstadoDepositoSaldo.PendienteValidacion, StringComparison.OrdinalIgnoreCase);

    public bool EsRechazado => string.Equals(Estado, "RECHAZADO", StringComparison.OrdinalIgnoreCase);

    public string TextoTipo => TipoNormal switch
    {
        "DEPOSITO" => EsRechazado ? "Depósito anulado" : EsPendiente ? "Depósito (por validar)" : "Depósito",
        "USO" => "Compra",
        "DEVOLUCION" => "Devuelto en efectivo",
        "REVERSA" => "Regresó a su saldo",
        // Abono o saldo inicial de la plataforma (anticipos) que se anuló.
        "ANULACION" => "Anulado en la plataforma",
        _ => Tipo
    };

    public string TextoMonto => (EsEntrada ? "+" : "−") + $"${Monto:N2}";

    public string ColorMonto => EsRechazado ? "#94A3B8" : EsPendiente ? "#B45309" : EsEntrada ? "#15803D" : "#B91C1C";

    public string TextoSaldoDespues => SaldoDespues is { } s ? $"Queda ${s:N2}" : string.Empty;

    public string TextoFecha =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM/yy HH:mm")
            : Fecha ?? string.Empty;

    public string TextoDetalle =>
        string.Join(" · ", new[] { Folio, Descripcion, Caja }.Where(t => !string.IsNullOrWhiteSpace(t)));
}


// ---------------- Depósito ----------------

public class DepositarSaldoRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = string.Empty;
    [JsonPropertyName("id_cliente")] public int IdCliente { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }

    /// <summary>01, 02, 03, 04, 28 (las mismas de los abonos).</summary>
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
}


public class ClienteComprobanteSaldo
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
}


/// <summary>El servidor puede mandar la caja como texto o como objeto.</summary>
public class CajaComprobanteSaldo
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
}


public class DepositoSaldo
{
    [JsonPropertyName("id_deposito")] public int IdDeposito { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("forma_pago_sat")] public string? FormaPagoSat { get; set; }
    [JsonPropertyName("forma_pago_texto")] public string? FormaPagoTexto { get; set; }
    [JsonPropertyName("tipo_transferencia")] public string? TipoTransferencia { get; set; }
    [JsonPropertyName("referencia")] public string? Referencia { get; set; }
    [JsonPropertyName("observaciones")] public string? Observaciones { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("saldo_anterior")] public decimal SaldoAnterior { get; set; }
    [JsonPropertyName("saldo_nuevo")] public decimal SaldoNuevo { get; set; }
    [JsonPropertyName("saldo_pendiente")] public decimal SaldoPendiente { get; set; }
    [JsonPropertyName("cliente")] public ClienteComprobanteSaldo? Cliente { get; set; }
    [JsonPropertyName("caja")] public CajaComprobanteSaldo? Caja { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }

    public bool EsPendienteValidacion =>
        string.Equals(Estado, EstadoDepositoSaldo.PendienteValidacion, StringComparison.OrdinalIgnoreCase);

    public string TextoFolio => string.IsNullOrWhiteSpace(Folio) ? $"DEP-{IdDeposito:00000}" : Folio!;

    public string TextoCaja => Caja?.Codigo ?? Caja?.Nombre ?? string.Empty;

    public string TextoFormaPago =>
        TipoTransferencia == NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito
            ? "Depósito bancario"
            : FormaPagoTexto ?? FormaPagoSaldo.Nombre(FormaPagoSat);

    public string TextoHora =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.ToString("HH:mm") : string.Empty;

    public string TextoRenglon => $"{TextoFolio} · {Cliente?.Nombre}";

    public string TextoMonto => $"${Monto:N2}";

    public string TextoEstado => EsPendienteValidacion ? "Por validar" : TextoFormaPago;
}


// ---------------- Devolución en efectivo ----------------

public class DevolverSaldoRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = string.Empty;
    [JsonPropertyName("id_cliente")] public int IdCliente { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("motivo")] public string Motivo { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_usuario")] public string SupervisorUsuario { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_password")] public string SupervisorPassword { get; set; } = string.Empty;
}


public class DevolucionSaldo
{
    [JsonPropertyName("id_devolucion")] public int IdDevolucion { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("motivo")] public string? Motivo { get; set; }
    [JsonPropertyName("saldo_anterior")] public decimal SaldoAnterior { get; set; }
    [JsonPropertyName("saldo_nuevo")] public decimal SaldoNuevo { get; set; }
    [JsonPropertyName("cliente")] public ClienteComprobanteSaldo? Cliente { get; set; }
    [JsonPropertyName("caja")] public CajaComprobanteSaldo? Caja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }

    public string TextoFolio => string.IsNullOrWhiteSpace(Folio) ? $"DSA-{IdDevolucion:00000}" : Folio!;

    public string TextoCaja => Caja?.Codigo ?? Caja?.Nombre ?? string.Empty;
}


/// <summary>Formas de pago para depositar saldo (las mismas que en abonos).</summary>
public sealed record FormaPagoSaldo(string Clave, string Texto, bool RequiereReferencia, bool QuedaPendiente, string? TipoTransferencia = null)
{
    public bool EsDeposito => TipoTransferencia == NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito;

    public string Icono => EsDeposito ? NovaCoreESDM.Models.Abonos.FormaPagoAbono.IconoDeposito : Clave switch
    {
        "01" => "M19 14V6c0-1.1-.9-2-2-2H3c-1.1 0-2 .9-2 2v8c0 1.1.9 2 2 2h14c1.1 0 2-.9 2-2zm-9-1c-1.66 0-3-1.34-3-3s1.34-3 3-3 3 1.34 3 3-1.34 3-3 3zm13-6v11c0 1.1-.9 2-2 2H4v-2h17V7h2z",
        "04" or "28" => "M20 4H4c-1.11 0-1.99.89-1.99 2L2 18c0 1.11.89 2 2 2h16c1.11 0 2-.89 2-2V6c0-1.11-.89-2-2-2zm0 14H4v-6h16v6zm0-10H4V6h16v2z",
        "03" => "M4 10h3v7H4zm6.5 0h3v7h-3zM2 19h20v3H2zm15-9h3v7h-3zm-5-9L2 6v2h20V6z",
        _ => "M14 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z"
    };

    public string Etiqueta => QuedaPendiente ? "se usa al validarse" : "se usa al momento";

    public override string ToString() => Texto;

    public static string Nombre(string? clave, string? tipoTransferencia = null) =>
        (tipoTransferencia == NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito && clave == "03"
            ? "Depósito bancario"
            : Todas.FirstOrDefault(f => f.Clave == clave)?.Texto) ?? clave ?? string.Empty;

    public static readonly IReadOnlyList<FormaPagoSaldo> Todas = new[]
    {
        new FormaPagoSaldo("01", "Efectivo", false, false),
        new FormaPagoSaldo("04", "Tarjeta de crédito", true, false),
        new FormaPagoSaldo("28", "Tarjeta de débito", true, false),
        new FormaPagoSaldo("03", "Transferencia", true, false, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoTransferencia),
        new FormaPagoSaldo("02", "Cheque", true, false),
        new FormaPagoSaldo("03", "Depósito bancario", true, false, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito)
    };
}
