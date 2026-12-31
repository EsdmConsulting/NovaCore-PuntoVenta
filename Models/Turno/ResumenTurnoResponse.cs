using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Turno;

public class ResumenTurnoResponse
{
    [JsonPropertyName("res")]
    public int Res { get; set; }

    [JsonPropertyName("msg")]
    public string? Msg { get; set; }

    [JsonPropertyName("data")]
    public ResumenTurnoData? Data { get; set; }
}


// =============================================================
// DATA
// =============================================================

public class ResumenTurnoData
{
    [JsonPropertyName("turno")]
    public ResumenTurnoInfo? Turno { get; set; }

    [JsonPropertyName("ventas")]
    public ResumenTurnoVentas? Ventas { get; set; }

    [JsonPropertyName("abonos_credito")]
    public ResumenTurnoAbonosCredito? AbonosCredito { get; set; }

    /// <summary>Saldos de clientes (monedero): depósitos, devoluciones y ventas pagadas con saldo.</summary>
    [JsonPropertyName("saldos_clientes")]
    public ResumenTurnoSaldos? SaldosClientes { get; set; }

    /// <summary>
    /// Cotizaciones / Remisiones cobradas en caja. Ya vienen sumadas en caja y
    /// cobros (efectivo en ventas_efectivo y efectivo_esperado): no se suman otra vez.
    /// </summary>
    [JsonPropertyName("documentos_cobrados")]
    public ResumenTurnoDocumentosCobrados? DocumentosCobrados { get; set; }

    [JsonPropertyName("cobros")]
    public ResumenTurnoCobros? Cobros { get; set; }

    [JsonPropertyName("caja")]
    public ResumenTurnoCaja? Caja { get; set; }

    [JsonPropertyName("graficas")]
    public ResumenTurnoGraficas? Graficas { get; set; }
}


// =============================================================
// TURNO
// =============================================================

public class ResumenTurnoInfo
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("uuid")]
    public string Uuid { get; set; } = string.Empty;

    [JsonPropertyName("id_caja")]
    public int IdCaja { get; set; }

    [JsonPropertyName("caja_codigo")]
    public string CajaCodigo { get; set; } = string.Empty;

    [JsonPropertyName("caja_nombre")]
    public string CajaNombre { get; set; } = string.Empty;

    [JsonPropertyName("id_usuario_apertura")]
    public int? IdUsuarioApertura { get; set; }

    [JsonPropertyName("usuario_apertura_nombre")]
    public string? UsuarioAperturaNombre { get; set; }

    [JsonPropertyName("usuario_apertura")]
    public string? UsuarioApertura { get; set; }

    [JsonPropertyName("estado")]
    public string Estado { get; set; } = string.Empty;

    [JsonPropertyName("fecha_apertura")]
    public string? FechaApertura { get; set; }

    [JsonPropertyName("fecha_cierre")]
    public string? FechaCierre { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    [JsonPropertyName("fondo_inicial")]
    public decimal FondoInicial { get; set; }

    [JsonPropertyName("ventas_pendientes")]
    public int VentasPendientes { get; set; }

    [JsonPropertyName("puede_cerrar")]
    public bool PuedeCerrar { get; set; }
}


// =============================================================
// VENTAS
// =============================================================

public class ResumenTurnoVentas
{
    [JsonPropertyName("cantidad")]
    public int Cantidad { get; set; }

    [JsonPropertyName("tickets")]
    public int Tickets { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("contado")]
    public decimal Contado { get; set; }

    [JsonPropertyName("credito")]
    public decimal Credito { get; set; }

    [JsonPropertyName("efectivo")]
    public decimal Efectivo { get; set; }

    [JsonPropertyName("tarjetas")]
    public decimal Tarjetas { get; set; }

    [JsonPropertyName("transferencias")]
    public decimal Transferencias { get; set; }

    /// <summary>Parte de «transferencias» que fue por depósito (ya incluida ahí).</summary>
    [JsonPropertyName("depositos")]
    public decimal Depositos { get; set; }

    // Tickets por forma de pago (un ticket con 2 formas cuenta en las 2).
    [JsonPropertyName("tickets_efectivo")] public int TicketsEfectivo { get; set; }
    [JsonPropertyName("tickets_tarjetas")] public int TicketsTarjetas { get; set; }
    [JsonPropertyName("tickets_transferencias")] public int TicketsTransferencias { get; set; }
    [JsonPropertyName("tickets_depositos")] public int TicketsDepositos { get; set; }
    [JsonPropertyName("tickets_credito")] public int TicketsCredito { get; set; }

    // Tarjetas separadas (SAT 04 crédito, 28 débito); ya incluidas en «tarjetas».
    [JsonPropertyName("tarjetas_credito")] public decimal? TarjetasCredito { get; set; }
    [JsonPropertyName("tarjetas_debito")] public decimal? TarjetasDebito { get; set; }
    [JsonPropertyName("tickets_tarjetas_credito")] public int TicketsTarjetasCredito { get; set; }
    [JsonPropertyName("tickets_tarjetas_debito")] public int TicketsTarjetasDebito { get; set; }
}


// =============================================================
// ABONOS DE CRÉDITO
// =============================================================

public class ResumenTurnoAbonosCredito
{
    [JsonPropertyName("cantidad")]
    public int Cantidad { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("efectivo")]
    public decimal Efectivo { get; set; }

    [JsonPropertyName("tarjetas")]
    public decimal Tarjetas { get; set; }

    [JsonPropertyName("transferencias")]
    public decimal Transferencias { get; set; }

    /// <summary>Parte de «transferencias» que fue por depósito (ya incluida ahí).</summary>
    [JsonPropertyName("depositos")]
    public decimal Depositos { get; set; }

    /// <summary>Abonos por transferencia/cheque esperando validación de Crédito (informativo, no suma al efectivo).</summary>
    [JsonPropertyName("pendientes_validacion")]
    public NovaCoreESDM.Models.Abonos.PendientesValidacion? PendientesValidacion { get; set; }
}


// =============================================================
// SALDOS DE CLIENTES (monedero)
// =============================================================

public class ResumenTurnoSaldos
{
    [JsonPropertyName("depositos")]
    public ResumenTurnoDepositosSaldo? Depositos { get; set; }

    /// <summary>Saldo devuelto en efectivo (sale de la gaveta).</summary>
    [JsonPropertyName("devoluciones")]
    public ResumenTurnoDevolucionesSaldo? Devoluciones { get; set; }

    /// <summary>Ventas pagadas con saldo (no es dinero que entre hoy a la caja).</summary>
    [JsonPropertyName("ventas_con_saldo")]
    public ResumenTurnoTotal? VentasConSaldo { get; set; }
}

public class ResumenTurnoDocumentosCobrados
{
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("efectivo")] public decimal Efectivo { get; set; }
    [JsonPropertyName("tarjetas_credito")] public decimal TarjetasCredito { get; set; }
    [JsonPropertyName("tarjetas_debito")] public decimal TarjetasDebito { get; set; }
    [JsonPropertyName("tarjetas")] public decimal Tarjetas { get; set; }
    /// <summary>Incluye los depósitos.</summary>
    [JsonPropertyName("transferencias")] public decimal Transferencias { get; set; }
    [JsonPropertyName("depositos")] public decimal Depositos { get; set; }
    [JsonPropertyName("cheques")] public decimal Cheques { get; set; }
    /// <summary>Anticipo ya cobrado antes en otro lado: no es ingreso del turno.</summary>
    [JsonPropertyName("anticipo_aplicado")] public decimal AnticipoAplicado { get; set; }
    [JsonPropertyName("total_cobrado")] public decimal TotalCobrado { get; set; }
    [JsonPropertyName("detalle")] public List<DocumentoCobradoTurno> Detalle { get; set; } = new();
}

public class DocumentoCobradoTurno
{
    [JsonPropertyName("id_cobro")] public int IdCobro { get; set; }
    [JsonPropertyName("folio_cobro")] public string? FolioCobro { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("remision")] public string? Remision { get; set; }
    [JsonPropertyName("cotizacion")] public string? Cotizacion { get; set; }
    [JsonPropertyName("cliente")] public string? Cliente { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
}

public class ResumenTurnoTotal
{
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
}

public class ResumenTurnoDepositosSaldo
{
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("efectivo")] public decimal Efectivo { get; set; }
    [JsonPropertyName("tarjetas")] public decimal Tarjetas { get; set; }
    [JsonPropertyName("transferencias")] public decimal Transferencias { get; set; }
    [JsonPropertyName("pendientes_validacion")] public ResumenTurnoTotal? PendientesValidacion { get; set; }
}

public class ResumenTurnoDevolucionesSaldo
{
    [JsonPropertyName("cantidad")] public int Cantidad { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("detalle")] public List<DevolucionSaldoTurno> Detalle { get; set; } = new();
}

public class DevolucionSaldoTurno
{
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("hora")] public string? Hora { get; set; }
    [JsonPropertyName("cliente")] public string? Cliente { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }

    public string TextoHora =>
        System.DateTime.TryParse(Hora, out var f) ? f.ToString("HH:mm") : Hora ?? string.Empty;
}


// =============================================================
// COBROS
// =============================================================

public class ResumenTurnoCobros
{
    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("efectivo")]
    public decimal Efectivo { get; set; }

    [JsonPropertyName("tarjetas")]
    public decimal Tarjetas { get; set; }

    [JsonPropertyName("transferencias")]
    public decimal Transferencias { get; set; }

    /// <summary>Parte de «transferencias» que fue por depósito (ya incluida ahí).</summary>
    [JsonPropertyName("depositos")]
    public decimal Depositos { get; set; }
}


// =============================================================
// CAJA
// =============================================================

public class ResumenTurnoCaja
{
    [JsonPropertyName("fondo_inicial")]
    public decimal FondoInicial { get; set; }

    [JsonPropertyName("ventas_efectivo")]
    public decimal VentasEfectivo { get; set; }

    [JsonPropertyName("ingresos")]
    public decimal Ingresos { get; set; }

    [JsonPropertyName("egresos")]
    public decimal Egresos { get; set; }

    [JsonPropertyName("retiros")]
    public decimal Retiros { get; set; }

    [JsonPropertyName("devoluciones")]
    public decimal Devoluciones { get; set; }

    [JsonPropertyName("efectivo_esperado")]
    public decimal EfectivoEsperado { get; set; }

    /// <summary>Efectivo teórico en gaveta y si pasó el tope de la caja.</summary>
    [JsonPropertyName("efectivo_teorico")]
    public decimal? EfectivoTeorico { get; set; }

    [JsonPropertyName("alerta_limite")]
    public bool AlertaLimite { get; set; }

    /// <summary>Retiros parciales del turno (folio, hora, supervisor, monto).</summary>
    [JsonPropertyName("retiros_detalle")]
    public System.Collections.Generic.List<NovaCoreESDM.Models.Retiros.RetiroDelTurno> RetirosDetalle { get; set; } = new();
}


// =============================================================
// GRÁFICAS
// =============================================================

public class ResumenTurnoGraficas
{
    [JsonPropertyName("formas_pago")]
    public List<ResumenTurnoGraficaFormaPago> FormasPago { get; set; } = new();

    [JsonPropertyName("tipo_venta")]
    public List<ResumenTurnoGraficaTipoVenta> TipoVenta { get; set; } = new();

    [JsonPropertyName("ventas_por_hora")]
    public List<ResumenTurnoGraficaVentaHora> VentasPorHora { get; set; } = new();
}


// =============================================================
// GRÁFICA: FORMAS DE PAGO
// =============================================================

public class ResumenTurnoGraficaFormaPago
{
    [JsonPropertyName("clave")]
    public string Clave { get; set; } = string.Empty;

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("porcentaje")]
    public decimal Porcentaje { get; set; }
}


// =============================================================
// GRÁFICA: TIPO DE VENTA
// =============================================================

public class ResumenTurnoGraficaTipoVenta
{
    [JsonPropertyName("clave")]
    public string Clave { get; set; } = string.Empty;

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } = string.Empty;

    [JsonPropertyName("total")]
    public decimal Total { get; set; }

    [JsonPropertyName("porcentaje")]
    public decimal Porcentaje { get; set; }
}


// =============================================================
// GRÁFICA: VENTAS POR HORA
// =============================================================

public class ResumenTurnoGraficaVentaHora
{
    [JsonPropertyName("hora")]
    public string Hora { get; set; } = string.Empty;

    [JsonPropertyName("cantidad_ventas")]
    public int CantidadVentas { get; set; }

    [JsonPropertyName("total")]
    public decimal Total { get; set; }
}