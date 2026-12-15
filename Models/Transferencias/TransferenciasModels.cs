using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NovaCoreESDM.Models.Transferencias;

// =============================================================
// Transferencias entre bodegas desde el POS (F3): enviar (sale de
// la bodega de esta caja y entra al instante en destino), recibir
// (firma de recibido) y listado/cierre del día.
// =============================================================

public static class EstadoTransferencia
{
    public const string PendienteFirma = "PENDIENTE_FIRMA";
    public const string RecibidoConforme = "RECIBIDO_CONFORME";
    public const string RecibidoConDiferencia = "RECIBIDO_CON_DIFERENCIA";

    public static string Texto(string? estado) => estado switch
    {
        RecibidoConforme => "Recibido conforme",
        RecibidoConDiferencia => "Recibido con diferencia",
        _ => "Pendiente de firma"
    };
}


public class UnidadInventario
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("tipo")] public string? Tipo { get; set; }
    [JsonPropertyName("id_empresa")] public int? IdEmpresa { get; set; }
    [JsonPropertyName("entre_empresas")] public bool EntreEmpresas { get; set; }

    public string Texto =>
        (string.IsNullOrWhiteSpace(Codigo) ? Nombre : $"{Codigo} · {Nombre}") +
        (string.IsNullOrWhiteSpace(Tipo) ? string.Empty : $"  ({Tipo})") +
        (EntreEmpresas ? "  ⚠ otra empresa" : string.Empty);

    public override string ToString() => Texto;
}


public class ContextoTransferencias
{
    [JsonPropertyName("permite_transferir")] public bool PermiteTransferir { get; set; }
    [JsonPropertyName("bodega_origen")] public UnidadInventario? BodegaOrigen { get; set; }
    [JsonPropertyName("destinos")] public List<UnidadInventario> Destinos { get; set; } = new();
}


public class ProductoTransferible
{
    [JsonPropertyName("id_producto")] public int IdProducto { get; set; }
    [JsonPropertyName("id_presentacion")] public int IdPresentacion { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("codigo_barras")] public string? CodigoBarras { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("presentacion")] public string? Presentacion { get; set; }
    [JsonPropertyName("unidad")] public string? Unidad { get; set; }
    [JsonPropertyName("factor")] public decimal Factor { get; set; } = 1;
    [JsonPropertyName("disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("permite_decimales")] public bool PermiteDecimales { get; set; }

    public string TextoDisponible => $"Hay {Numero(Disponible)} {Unidad}".Trim();

    public string TextoDetalle =>
        string.Join(" · ", new[] { Codigo, Presentacion, TextoDisponible }.Where(t => !string.IsNullOrWhiteSpace(t)));

    public static string Numero(decimal v) =>
        v == decimal.Truncate(v) ? v.ToString("0", CultureInfo.InvariantCulture) : v.ToString("0.###", CultureInfo.InvariantCulture);
}


/// <summary>Renglón capturado para enviar.</summary>
public partial class RenglonTransferencia : ObservableObject
{
    public ProductoTransferible Producto { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Cantidad), nameof(Excede), nameof(Invalida), nameof(TextoAviso))]
    private string _textoCantidad = "1";

    public RenglonTransferencia(ProductoTransferible producto) => Producto = producto;

    public decimal Cantidad =>
        decimal.TryParse((TextoCantidad ?? string.Empty).Replace(",", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var c) ? c : 0m;

    public bool Invalida => Cantidad <= 0 || (!Producto.PermiteDecimales && Cantidad != decimal.Truncate(Cantidad));

    public bool Excede => Cantidad > Producto.Disponible;

    public string TextoAviso =>
        Invalida ? (Cantidad <= 0 ? "Cantidad inválida" : "Solo piezas enteras")
        : Excede ? $"Solo hay {ProductoTransferible.Numero(Producto.Disponible)}"
        : string.Empty;
}


public class DetalleTransferido
{
    [JsonPropertyName("id_producto")] public int IdProducto { get; set; }
    [JsonPropertyName("id_presentacion")] public int IdPresentacion { get; set; }
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("presentacion")] public string? Presentacion { get; set; }
    [JsonPropertyName("unidad")] public string? Unidad { get; set; }
    [JsonPropertyName("cantidad")] public decimal Cantidad { get; set; }
    [JsonPropertyName("cantidad_recibida")] public decimal? CantidadRecibida { get; set; }
    [JsonPropertyName("factor")] public decimal Factor { get; set; } = 1;

    public string TextoCantidad => ProductoTransferible.Numero(Cantidad);
}


/// <summary>Línea editable al recibir con diferencia.</summary>
public partial class RenglonRecepcion : ObservableObject
{
    public DetalleTransferido Detalle { get; }

    [ObservableProperty]
    private string _textoRecibido;

    public RenglonRecepcion(DetalleTransferido detalle)
    {
        Detalle = detalle;
        _textoRecibido = ProductoTransferible.Numero(detalle.Cantidad);
    }

    public decimal Recibido =>
        decimal.TryParse((TextoRecibido ?? string.Empty).Replace(",", string.Empty), NumberStyles.Number, CultureInfo.InvariantCulture, out var c) && c >= 0 ? c : -1m;
}


public class RecepcionTransferencia
{
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("recibe")] public string? Recibe { get; set; }
    [JsonPropertyName("nota")] public string? Nota { get; set; }
}


/// <summary>Transferencia registrada (lo que lleva el ticket).</summary>
public class Transferencia
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("hora")] public string? Hora { get; set; }
    [JsonPropertyName("origen")] public UnidadInventario? Origen { get; set; }
    [JsonPropertyName("destino")] public UnidadInventario? Destino { get; set; }
    [JsonPropertyName("entre_empresas")] public bool EntreEmpresas { get; set; }
    [JsonPropertyName("usuario")] public string? Usuario { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("observaciones")] public string? Observaciones { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("detalles")] public List<DetalleTransferido> Detalles
    {
        get => _detalles;
        set => _detalles = value ?? new();   // el servidor puede mandar null
    }

    private List<DetalleTransferido> _detalles = new();
    [JsonPropertyName("partidas")] public int Partidas { get; set; }
    [JsonPropertyName("total_unidades")] public decimal TotalUnidades { get; set; }
    [JsonPropertyName("recepcion")] public RecepcionTransferencia? Recepcion { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }
    [JsonPropertyName("aviso_fiscal")] public string? AvisoFiscal { get; set; }
    [JsonPropertyName("cierre")] public CierreResumen? Cierre { get; set; }

    public string TextoFolio => !string.IsNullOrWhiteSpace(Folio) ? Folio! : $"TRF-{Id:00000}";

    public string TextoRuta => $"{Origen?.Codigo ?? Origen?.Nombre} → {Destino?.Codigo ?? Destino?.Nombre}";

    public string TextoEstado => EstadoTransferencia.Texto(Estado);

    public bool EsPendiente => Estado is null or EstadoTransferencia.PendienteFirma;

    public string TextoHora
    {
        get
        {
            var texto = Hora ?? Fecha;
            return DateTime.TryParse(texto, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
                ? f.ToString("HH:mm", CultureInfo.InvariantCulture)
                : texto ?? string.Empty;
        }
    }

    public string TextoResumen
    {
        get
        {
            var partidas = Partidas > 0 ? Partidas : Detalles.Count;
            return $"{partidas} {(partidas == 1 ? "partida" : "partidas")} · {ProductoTransferible.Numero(TotalUnidades)} {(TotalUnidades == 1 ? "unidad" : "unidades")}";
        }
    }
}


public class TransferenciasDelDia
{
    [JsonPropertyName("enviadas")] public List<Transferencia> Enviadas { get; set; } = new();
    [JsonPropertyName("recibidas")] public List<Transferencia> Recibidas { get; set; } = new();
    [JsonPropertyName("cierre")] public CierreResumen? Cierre { get; set; }
}


public class CierreResumen
{
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
}


public class BodegaCierre
{
    [JsonPropertyName("id_destino")] public int IdDestino { get; set; }
    [JsonPropertyName("destino")] public string? Destino { get; set; }
    [JsonPropertyName("salidas")] public decimal Salidas { get; set; }
    [JsonPropertyName("entradas")] public decimal Entradas { get; set; }
    [JsonPropertyName("pendiente_firma")] public decimal PendienteFirma { get; set; }
}


public class ProductoCierre
{
    [JsonPropertyName("codigo")] public string? Codigo { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("presentacion")] public string? Presentacion { get; set; }
    [JsonPropertyName("unidad")] public string? Unidad { get; set; }
    [JsonPropertyName("total_salidas")] public decimal TotalSalidas { get; set; }
    [JsonPropertyName("total_entradas")] public decimal TotalEntradas { get; set; }
    [JsonPropertyName("pendiente_firma")] public decimal PendienteFirma { get; set; }
    [JsonPropertyName("diferencia")] public decimal Diferencia { get; set; }
    [JsonPropertyName("bodegas")] public List<BodegaCierre> Bodegas { get; set; } = new();

    public string TextoBodegas => string.Join(", ", Bodegas.Select(b => b.Destino).Where(d => !string.IsNullOrWhiteSpace(d)));
}


public class TotalesCierre
{
    [JsonPropertyName("transferencias")] public int Transferencias { get; set; }
    [JsonPropertyName("partidas")] public int Partidas { get; set; }
    [JsonPropertyName("total_salidas")] public decimal TotalSalidas { get; set; }
    [JsonPropertyName("total_entradas")] public decimal TotalEntradas { get; set; }
    [JsonPropertyName("pendientes")] public int Pendientes { get; set; }
    [JsonPropertyName("conformes")] public int Conformes { get; set; }
    [JsonPropertyName("con_diferencia")] public int ConDiferencia { get; set; }
    [JsonPropertyName("entre_empresas")] public int EntreEmpresas { get; set; }
}


/// <summary>Cierre diario (reporte consolidado).</summary>
public class CierreTransferencias
{
    [JsonPropertyName("folio_cierre")] public string? FolioCierre { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("bodega")] public UnidadInventario? Bodega { get; set; }
    [JsonPropertyName("transferencias")] public List<Transferencia> Transferencias { get; set; } = new();
    [JsonPropertyName("por_producto")] public List<ProductoCierre> PorProducto { get; set; } = new();
    [JsonPropertyName("cerrado_en")] public string? CerradoEn { get; set; }
    [JsonPropertyName("usuario")] public string? Usuario { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("totales")] public TotalesCierre? Totales { get; set; }

    public string? CerradoPor => Supervisor ?? Usuario;
}


// ---------------- Peticiones ----------------

public class DetalleEnvio
{
    [JsonPropertyName("id_producto")] public int IdProducto { get; set; }
    [JsonPropertyName("id_presentacion")] public int IdPresentacion { get; set; }
    [JsonPropertyName("cantidad")] public decimal Cantidad { get; set; }
}


public class EnviarTransferenciaRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("id_destino")] public int IdDestino { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("detalles")] public List<DetalleEnvio> Detalles { get; set; } = new();
    [JsonPropertyName("supervisor_usuario")] public string SupervisorUsuario { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_password")] public string SupervisorPassword { get; set; } = string.Empty;
}


public class DetalleRecibido
{
    [JsonPropertyName("id_producto")] public int IdProducto { get; set; }
    [JsonPropertyName("id_presentacion")] public int IdPresentacion { get; set; }
    [JsonPropertyName("cantidad_recibida")] public decimal CantidadRecibida { get; set; }
}


public class RecibirTransferenciaRequest
{
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }

    [JsonPropertyName("folio")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Folio { get; set; }

    [JsonPropertyName("conforme")] public bool Conforme { get; set; } = true;

    [JsonPropertyName("nota")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Nota { get; set; }

    [JsonPropertyName("detalles")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<DetalleRecibido>? Detalles { get; set; }
}


public class CerrarDiaRequest
{
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }

    [JsonPropertyName("fecha")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Fecha { get; set; }

    [JsonPropertyName("supervisor_usuario")] public string SupervisorUsuario { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_password")] public string SupervisorPassword { get; set; } = string.Empty;
}


/// <summary>Renglón sin existencia (EXISTENCIA_INSUFICIENTE).</summary>
public class RenglonSinExistencia
{
    [JsonPropertyName("id_producto")] public int IdProducto { get; set; }
    [JsonPropertyName("id_presentacion")] public int IdPresentacion { get; set; }
    [JsonPropertyName("nombre")] public string? Nombre { get; set; }
    [JsonPropertyName("disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("solicitado")] public decimal Solicitado { get; set; }
}


/// <summary>data de error de enviar (renglones sin existencia).</summary>
public class ErrorEnvio
{
    [JsonPropertyName("renglones")] public List<RenglonSinExistencia> Renglones { get; set; } = new();
}
