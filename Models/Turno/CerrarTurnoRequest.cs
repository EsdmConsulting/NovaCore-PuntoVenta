using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Turno;

public class CerrarTurnoRequest
{
    [JsonPropertyName("id_turno")]
    public int IdTurno { get; set; }

    [JsonPropertyName("efectivo_declarado")]
    public decimal EfectivoDeclarado { get; set; }

    [JsonPropertyName("observaciones")]
    public string? Observaciones { get; set; }

    /// <summary>
    /// Conteo del efectivo: denominación ("1000" … "0.50") → piezas. Solo se
    /// envía si hay. efectivo_declarado = suma de denominación × piezas.
    /// </summary>
    [JsonPropertyName("desglose_efectivo")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public System.Collections.Generic.Dictionary<string, int>? DesgloseEfectivo { get; set; }
}