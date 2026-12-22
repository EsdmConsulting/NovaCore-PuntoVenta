using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Turno;

/// <summary>Fondo que deja la cajera al cerrar para el siguiente turno.</summary>
public class FondoSiguienteRequest
{
    [JsonPropertyName("monto")]
    public decimal Monto { get; set; }

    [JsonPropertyName("observaciones")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Observaciones { get; set; }
}

public class FondoSugerido
{
    [JsonPropertyName("id_fondo")] public int IdFondo { get; set; }
    [JsonPropertyName("monto")] public decimal Monto { get; set; }
    [JsonPropertyName("id_turno_origen")] public int IdTurnoOrigen { get; set; }
    [JsonPropertyName("usuario_nombre")] public string? UsuarioNombre { get; set; }
    [JsonPropertyName("fecha")] public string? Fecha { get; set; }
}

public class FondoSugeridoResponse
{
    [JsonPropertyName("res")] public int Res { get; set; }
    [JsonPropertyName("msg")] public string? Msg { get; set; }
    [JsonPropertyName("data")] public FondoSugerido? Data { get; set; }
}

/// <summary>Copia en el equipo: se propone aunque el servidor no responda y se reenvía.</summary>
public class FondoSiguienteLocal
{
    public int IdCaja { get; set; }
    public int IdTurnoOrigen { get; set; }
    public decimal Monto { get; set; }
    public string? Cajera { get; set; }
    public string? Fecha { get; set; }
    public bool Enviado { get; set; }
    public int IdFondo { get; set; }
}
