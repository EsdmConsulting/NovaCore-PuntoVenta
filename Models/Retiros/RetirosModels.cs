using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;
using NovaCoreESDM.Models.CobroTickets;

namespace NovaCoreESDM.Models.Retiros;

// =============================================================
// Retiros parciales de efectivo (sangrías supervisadas, F4).
// El supervisor autoriza con su usuario y contraseña en el mismo
// envío; el servidor valida el efectivo disponible del turno.
// =============================================================

public class EfectivoDisponible
{
    [JsonPropertyName("efectivo_disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("limite_efectivo_gaveta")] public decimal? Limite { get; set; }
    [JsonPropertyName("alerta_limite")] public bool AlertaLimite { get; set; }
}


/// <summary>Un renglón de la calculadora de billetes.</summary>
public partial class Denominacion : ObservableObject
{
    public int Valor { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Subtotal), nameof(TextoSubtotal))]
    private string _cantidad = string.Empty;

    public Denominacion(int valor) => Valor = valor;

    public int Piezas => int.TryParse(Cantidad, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;

    public decimal Subtotal => Piezas * Valor;

    public string TextoValor => $"${Valor:N0}";

    public string TextoSubtotal => Subtotal > 0 ? $"${Subtotal:N2}" : string.Empty;
}


/// <summary>POST api/pos/retiros.</summary>
public class RegistrarRetiroRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }

    [JsonPropertyName("desglose")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? Desglose { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }

    [JsonPropertyName("supervisor_usuario")] public string SupervisorUsuario { get; set; } = string.Empty;
    [JsonPropertyName("supervisor_password")] public string SupervisorPassword { get; set; } = string.Empty;
}


/// <summary>Retiro registrado (lo que llevan los 2 vales).</summary>
public class RetiroRegistrado
{
    [JsonPropertyName("id_retiro")] public int IdRetiro { get; set; }
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
    [JsonPropertyName("caja")] public CajaReferencia? Caja { get; set; }
    [JsonPropertyName("cajero")] public string? Cajero { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("monto_letra")] public string? MontoLetra { get; set; }
    [JsonPropertyName("desglose")] public Dictionary<string, int>? Desglose { get; set; }
    [JsonPropertyName("observaciones")] public string? Observaciones { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }
    [JsonPropertyName("efectivo_disponible_antes")] public decimal? DisponibleAntes { get; set; }
    [JsonPropertyName("efectivo_disponible_nuevo")] public decimal? DisponibleNuevo { get; set; }
    [JsonPropertyName("idempotente")] public bool Idempotente { get; set; }

    /// <summary>En MONTO_EXCEDE_DISPONIBLE: lo máximo que hay en gaveta.</summary>
    [JsonPropertyName("efectivo_disponible")] public decimal? EfectivoDisponible { get; set; }

    public string TextoFolio => !string.IsNullOrWhiteSpace(Folio) ? Folio! : $"RET-{IdRetiro:00000}";

    public string TextoMonto => $"${Monto:N2}";

    public string TextoFechaCorta =>
        DateTime.TryParse(Fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM HH:mm", CultureInfo.InvariantCulture)
            : Fecha ?? string.Empty;

    public string TextoEstado => Estado switch
    {
        "RECIBIDO_BOVEDA" => "En bóveda",
        "DIFERENCIA" => "Diferencia",
        "CANCELADO" => "Cancelado",
        _ => "En tránsito"
    };

    /// <summary>Para la búsqueda por folio: caja, fecha, cajero y supervisor en una línea.</summary>
    public string TextoDetalle =>
        string.Join(" · ", new[] { Caja?.Codigo, TextoFechaCorta, Cajero, Supervisor is null ? null : $"Autorizó {Supervisor}" }
            .Where(t => !string.IsNullOrWhiteSpace(t)));
}


/// <summary>Retiro en el detalle del corte.</summary>
public class RetiroDelTurno
{
    [JsonPropertyName("folio")] public string? Folio { get; set; }
    [JsonPropertyName("hora")] public string? Hora { get; set; }
    [JsonPropertyName("supervisor")] public string? Supervisor { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("estado")] public string? Estado { get; set; }

    public string TextoHora =>
        DateTime.TryParse(Hora, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("HH:mm", CultureInfo.InvariantCulture)
            : Hora ?? string.Empty;

    public string TextoEstado => Estado switch
    {
        "RECIBIDO_BOVEDA" => "En bóveda",
        "DIFERENCIA" => "Diferencia",
        _ => "En tránsito"
    };
}
