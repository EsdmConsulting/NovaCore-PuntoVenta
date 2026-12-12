using System.Globalization;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Ventas;

/// <summary>
/// Precio por volumen del renglón ("escala" del servidor): qué tipo de precio
/// aplicó por la cantidad y cuánto falta para el siguiente.
/// </summary>
public class EscalaPrecioLinea
{
    [JsonPropertyName("tipo_aplicado")]
    public string? TipoAplicado { get; set; }

    [JsonPropertyName("desde")]
    public decimal? Desde { get; set; }

    [JsonPropertyName("siguiente")]
    public SiguienteEscalaPrecio? Siguiente { get; set; }
}


public class SiguienteEscalaPrecio
{
    [JsonPropertyName("desde")]
    public decimal Desde { get; set; }

    [JsonPropertyName("tipo_precio")]
    public string? TipoPrecio { get; set; }

    [JsonPropertyName("precio_unitario")]
    public decimal PrecioUnitario { get; set; }

    public static string Numero(decimal valor) =>
        valor == decimal.Truncate(valor)
            ? valor.ToString("0", CultureInfo.InvariantCulture)
            : valor.ToString("0.###", CultureInfo.InvariantCulture);
}
