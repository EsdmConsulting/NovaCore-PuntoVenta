using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Documentos;

// =============================================================
// Cotizaciones / Remisiones que se pagan en caja
// (api/pos/documentos-por-cobrar). Siempre se cobra el total, con
// pago mixto; el servidor genera la remisión si es cotización y deja
// los pagos en el turno y la caja con el folio del documento.
// =============================================================

public static class TipoDocumentoCobro
{
    public const string Cotizacion = "COTIZACION";
    public const string Remision = "REMISION";
}


public static class ModalidadCobro
{
    public const string Pago = "PAGO";
    public const string Credito = "CREDITO";
}


public class ClienteDocumento
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("rfc")] public string? Rfc { get; set; }
}


public class DocumentoRelacionado
{
    [JsonPropertyName("tipo")] public string? Tipo { get; set; }
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
}


public class CreditoDocumento
{
    [JsonPropertyName("maneja_credito")] public bool ManejaCredito { get; set; }
    [JsonPropertyName("puede_vender_credito")] public bool PuedeVenderCredito { get; set; }
    [JsonPropertyName("disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("motivos_bloqueo")] public List<string> MotivosBloqueo { get; set; } = new();
}


public class PartidaDocumento
{
    [JsonPropertyName("descripcion")] public string Descripcion { get; set; } = string.Empty;
    [JsonPropertyName("cantidad")] public decimal Cantidad { get; set; }
    [JsonPropertyName("unidad")] public string? Unidad { get; set; }
    [JsonPropertyName("importe")] public decimal Importe { get; set; }

    public string TextoCantidad => $"{Cantidad.ToString("0.###", CultureInfo.InvariantCulture)} {Unidad}".Trim();
    public string TextoImporte => $"${Importe:N2}";
}


public class DocumentoPorCobrar
{
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = string.Empty;
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("folio")] public string Folio { get; set; } = string.Empty;
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("cliente")] public ClienteDocumento? Cliente { get; set; }
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("por_cobrar")] public decimal PorCobrar { get; set; }
    [JsonPropertyName("relacionado")] public DocumentoRelacionado? Relacionado { get; set; }
    [JsonPropertyName("anticipo_disponible")] public decimal AnticipoDisponible { get; set; }

    /// <summary>El anticipo cubre el total: se puede pagar con él (como único pago).</summary>
    [JsonPropertyName("anticipo_cubre")] public bool? AnticipoCubre { get; set; }

    [JsonPropertyName("credito")] public CreditoDocumento? Credito { get; set; }
    [JsonPropertyName("partidas")] public List<PartidaDocumento> Partidas { get; set; } = new();

    public bool EsCotizacion => string.Equals(Tipo, TipoDocumentoCobro.Cotizacion, StringComparison.OrdinalIgnoreCase);

    public string TextoTipo => EsCotizacion ? "Cotización" : "Remisión";

    public string NombreCliente => Cliente?.Nombre ?? string.Empty;

    /// <summary>Lo que se cobra hoy: siempre el total pendiente.</summary>
    public decimal ACobrar => PorCobrar > 0 ? PorCobrar : Total;

    public string TextoACobrar => $"${ACobrar:N2}";

    public bool TieneAnticipo => AnticipoDisponible > 0;

    public bool TieneRelacionado => Relacionado is { Id: > 0 };

    public string TextoRelacionado =>
        Relacionado is { Id: > 0 } r
            ? $"{(string.Equals(r.Tipo, TipoDocumentoCobro.Cotizacion, StringComparison.OrdinalIgnoreCase) ? "De la cotización" : "Remisión")} {r.Folio}"
            : string.Empty;

    public string TextoFecha =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.ToString("dd/MM/yyyy") : Fecha ?? string.Empty;

    public string TextoDetalle =>
        string.Join(" · ", new[] { TextoFecha, Cliente?.Rfc, TextoRelacionado }.Where(t => !string.IsNullOrWhiteSpace(t)));
}


public class ListaDocumentosPorCobrar
{
    [JsonPropertyName("documentos")] public List<DocumentoPorCobrar> Documentos { get; set; } = new();
    [JsonPropertyName("total")] public int Total { get; set; }
    [JsonPropertyName("pagina")] public int Pagina { get; set; } = 1;
    [JsonPropertyName("por_pagina")] public int PorPagina { get; set; } = 30;
}


// ---------------- Cobro ----------------

public class PagoDocumentoRequest
{
    [JsonPropertyName("forma_pago_sat")] public string FormaPagoSat { get; set; } = "01";
    [JsonPropertyName("monto")] public decimal Monto { get; set; }

    [JsonPropertyName("id_banco")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? IdBanco { get; set; }

    [JsonPropertyName("referencia")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Referencia { get; set; }

    [JsonPropertyName("tipo_transferencia")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? TipoTransferencia { get; set; }

    [JsonPropertyName("autorizacion")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Autorizacion { get; set; }
}


public class CobrarDocumentoRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("tipo")] public string Tipo { get; set; } = string.Empty;
    [JsonPropertyName("id_documento")] public int IdDocumento { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("modalidad")] public string Modalidad { get; set; } = ModalidadCobro.Pago;
    [JsonPropertyName("pagos")] public List<PagoDocumentoRequest> Pagos { get; set; } = new();

    /// <summary>La cajera confirmó cobrar aunque la autorización de tarjeta ya se usó (AUTORIZACION_DUPLICADA).</summary>
    [JsonPropertyName("confirmar_autorizacion_duplicada")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ConfirmarAutorizacionDuplicada { get; set; }
}


public class CancelarCobroDocumentoRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("motivo")] public string Motivo { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_usuario")] public string SupervisorUsuario { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_password")] public string SupervisorPassword { get; set; } = string.Empty;
}


public class PagoComprobante
{
    [JsonPropertyName("forma_pago_sat")] public string? FormaPagoSat { get; set; }
    [JsonPropertyName("forma_pago_texto")] public string? FormaPagoTexto { get; set; }
    [JsonPropertyName("tipo_transferencia")] public string? TipoTransferencia { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("referencia")] public string? Referencia { get; set; }
    [JsonPropertyName("autorizacion")] public string? Autorizacion { get; set; }
    [JsonPropertyName("banco")] public string? Banco { get; set; }

    /// <summary>Lo que se imprime como referencia: la autorización (tarjeta) o la referencia.</summary>
    public string? TextoReferencia => !string.IsNullOrWhiteSpace(Autorizacion) ? Autorizacion : Referencia;

    public string TextoForma => FormaPagoTexto ?? FormaPagoDocumento.NombreDe(FormaPagoSat, TipoTransferencia);
}


public class CajaCobro
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
}


public class CancelacionCobro
{
    [JsonPropertyName("motivo")] public string? Motivo { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
}


public class ListaCobrosDocumento
{
    [JsonPropertyName("cobros")] public List<CobroDocumento> Cobros { get; set; } = new();
}


public class CobroDocumento
{
    [JsonPropertyName("id_cobro")] public int IdCobro { get; set; }
    [JsonPropertyName("folio_cobro")] public string? FolioCobro { get; set; }
    [JsonPropertyName("remision")] public DocumentoRelacionado? Remision { get; set; }
    [JsonPropertyName("cotizacion")] public DocumentoRelacionado? Cotizacion { get; set; }
    [JsonPropertyName("cliente")] public ClienteDocumento? Cliente { get; set; }
    [JsonPropertyName("pagos")] public List<PagoComprobante> Pagos { get; set; } = new();
    [JsonPropertyName("total")] public decimal Total { get; set; }
    [JsonPropertyName("modalidad")] public string? Modalidad { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("caja")] public CajaCobro? Caja { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }
    [JsonPropertyName("factura_pendiente")] public bool FacturaPendiente { get; set; }
    [JsonPropertyName("anticipo_restante")] public decimal? AnticipoRestante { get; set; }
    [JsonPropertyName("cancelacion")] public CancelacionCobro? Cancelacion { get; set; }
    [JsonPropertyName("puede_cancelar")] public bool? PuedeCancelar { get; set; }

    // DOCUMENTO_RELACIONADO: en «data» viene {tipo, id, folio} de la remisión que sí se cobra.
    [JsonPropertyName("tipo")] public string? TipoRelacionado { get; set; }
    [JsonPropertyName("id")] public int IdRelacionado { get; set; }
    [JsonPropertyName("folio")] public string? FolioRelacionado { get; set; }

    public string TextoCaja => Caja?.Codigo ?? Caja?.Nombre ?? string.Empty;

    /// <summary>Se ofrece cancelar si no está cancelado y el servidor no dice que no.</summary>
    public bool MostrarCancelar => !EstaCancelado && PuedeCancelar != false;

    public bool EsCredito => string.Equals(Modalidad, ModalidadCobro.Credito, StringComparison.OrdinalIgnoreCase);

    public bool EstaCancelado =>
        string.Equals(Estado, "CANCELADO", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Estado, "RECHAZADO", StringComparison.OrdinalIgnoreCase);

    public string TextoFolio => !string.IsNullOrWhiteSpace(FolioCobro) ? FolioCobro! : $"CDC-{IdCobro:00000}";

    public string TextoDocumento => Remision?.Folio ?? Cotizacion?.Folio ?? string.Empty;

    public string TextoRenglon => $"{TextoDocumento} · {Cliente?.Nombre}";

    public string TextoMonto => $"${Total:N2}";

    public string TextoEstado => EstaCancelado ? "Cancelado" : EsCredito ? "A crédito" : string.Join(" + ", Pagos.Select(p => p.TextoForma));

    public string ColorMonto => EstaCancelado ? "#94A3B8" : "#15803D";

    public string TextoHora =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f.ToString("HH:mm") : string.Empty;
}


// ---------------- Formas de pago de la pantalla ----------------

/// <summary>Formas que acepta el cobro de documentos. Todas quedan aplicadas al momento.</summary>
public sealed record FormaPagoDocumento(string Clave, string Nombre, bool RequiereReferencia, bool PideCuenta, string? TipoTransferencia, string Icono)
{
    public const string ClaveAnticipo = "30";

    public bool EsAnticipo => Clave == ClaveAnticipo;
    public bool EsTarjeta => Clave is "04" or "28";

    public string EtiquetaReferencia => Clave switch
    {
        "04" or "28" => "AUTORIZACIÓN DEL VOUCHER (OBLIGATORIO)",
        "02" => "NÚMERO DE CHEQUE (OBLIGATORIO)",
        _ => "REFERENCIA / FOLIO BANCARIO (OBLIGATORIO)"
    };

    public override string ToString() => Nombre;

    public static string NombreDe(string? clave, string? tipoTransferencia = null) =>
        (clave == "03" && tipoTransferencia == NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito
            ? "Depósito bancario"
            : Todas.FirstOrDefault(f => f.Clave == clave)?.Nombre) ?? clave ?? string.Empty;

    private const string IconoEfectivo = "M11.8 10.9c-2.27-.59-3-1.2-3-2.15 0-1.09 1.01-1.85 2.7-1.85 1.78 0 2.44.85 2.5 2.1h2.21c-.07-1.72-1.12-3.3-3.21-3.81V3h-3v2.16c-1.94.42-3.5 1.68-3.5 3.61 0 2.31 1.91 3.46 4.7 4.13 2.5.6 3 1.48 3 2.41 0 .69-.49 1.79-2.7 1.79-2.06 0-2.87-.92-2.98-2.1h-2.2c.12 2.19 1.76 3.42 3.68 3.83V21h3v-2.15c1.95-.37 3.5-1.5 3.5-3.55 0-2.84-2.43-3.81-4.7-4.4z";
    private const string IconoTarjeta = "M20 4H4c-1.11 0-1.99.89-1.99 2L2 18c0 1.11.89 2 2 2h16c1.11 0 2-.89 2-2V6c0-1.11-.89-2-2-2zm0 14H4v-6h16v6zm0-10H4V6h16v2z";
    private const string IconoBanco = "M4 10h3v7H4zm6.5 0h3v7h-3zM2 19h20v3H2zm15-9h3v7h-3zm-5-9L2 6v2h20V6z";
    private const string IconoDocumento = "M14 2H6c-1.1 0-2 .9-2 2v16c0 1.1.9 2 2 2h12c1.1 0 2-.9 2-2V8l-6-6zm2 16H8v-2h8v2zm0-4H8v-2h8v2zm-3-5V3.5L18.5 9H13z";
    private const string IconoAnticipo = "M21 18v1c0 1.1-.9 2-2 2H5c-1.11 0-2-.9-2-2V5c0-1.1.89-2 2-2h14c1.1 0 2 .9 2 2v1h-9c-1.11 0-2 .9-2 2v8c0 1.1.89 2 2 2h9zm-9-2h10V8H12v8zm4-2.5c-.83 0-1.5-.67-1.5-1.5s.67-1.5 1.5-1.5 1.5.67 1.5 1.5-.67 1.5-1.5 1.5z";

    public static readonly FormaPagoDocumento Anticipo =
        new(ClaveAnticipo, "Anticipo del cliente", false, false, null, IconoAnticipo);

    public static readonly IReadOnlyList<FormaPagoDocumento> Todas = new[]
    {
        new FormaPagoDocumento("01", "Efectivo", false, false, null, IconoEfectivo),
        new FormaPagoDocumento("04", "Tarjeta de crédito", true, false, null, IconoTarjeta),
        new FormaPagoDocumento("28", "Tarjeta de débito", true, false, null, IconoTarjeta),
        new FormaPagoDocumento("03", "Transferencia", true, true, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoTransferencia, IconoBanco),
        new FormaPagoDocumento("03", "Depósito bancario", true, true, NovaCoreESDM.Models.Ventas.FormasPagoPos.TipoDeposito, IconoEfectivo),
        new FormaPagoDocumento("02", "Cheque", true, true, null, IconoDocumento),
        Anticipo
    };
}


/// <summary>Un pago ya capturado del cobro mixto.</summary>
public sealed class PagoCapturado
{
    public FormaPagoDocumento Forma { get; init; } = FormaPagoDocumento.Todas[0];
    public decimal Monto { get; init; }
    public string? Referencia { get; init; }
    public NovaCoreESDM.Models.Ventas.CuentaTransferencia? Cuenta { get; init; }

    public string TextoForma => Forma.Nombre;
    public string TextoMonto => $"${Monto:N2}";

    public string TextoDetalle =>
        string.Join(" · ", new[]
        {
            string.IsNullOrWhiteSpace(Referencia) ? null : $"Ref. {Referencia}",
            Cuenta?.Banco
        }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public PagoDocumentoRequest ARequest() => new()
    {
        FormaPagoSat = Forma.Clave,
        Monto = Monto,
        IdBanco = Cuenta?.Id,
        Referencia = string.IsNullOrWhiteSpace(Referencia) ? null : Referencia.Trim(),
        Autorizacion = Forma.EsTarjeta && !string.IsNullOrWhiteSpace(Referencia) ? Referencia.Trim() : null,
        TipoTransferencia = Forma.TipoTransferencia
    };

    public PagoComprobante AComprobante() => new()
    {
        FormaPagoSat = Forma.Clave,
        FormaPagoTexto = Forma.Nombre,
        TipoTransferencia = Forma.TipoTransferencia,
        Monto = Monto,
        Referencia = Forma.EsTarjeta ? null : Referencia,
        Autorizacion = Forma.EsTarjeta ? Referencia : null,
        Banco = Cuenta?.Banco
    };
}
