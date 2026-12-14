using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Productos;

public class PresentacionProducto
{
    [JsonPropertyName("Id")]
    public int Id { get; set; }

    [JsonPropertyName("NombrePresentacion")]
    public string NombrePresentacion { get; set; } = string.Empty;

    [JsonPropertyName("UnidadMedida")]
    public string UnidadMedida { get; set; } = string.Empty;

    [JsonPropertyName("FactorConversion")]
    public decimal FactorConversion { get; set; }

    [JsonPropertyName("CodigoBarras")]
    public string CodigoBarras { get; set; } = string.Empty;

    // Otros códigos de esta misma presentación (tabla de códigos
    // adicionales del servidor), p. ej. los códigos alternos del sistema
    // anterior: «1900C» = caja de 24. La caja los busca igual que CodigoBarras.
    [JsonPropertyName("CodigosAdicionales")]
    public List<string> CodigosAdicionales { get; set; } = new();

    [JsonPropertyName("EsBase")]
    public bool EsBase { get; set; }

    [JsonPropertyName("Estatus")]
    public int Estatus { get; set; }

    [JsonPropertyName("Precios")]
    public List<PrecioProducto> Precios { get; set; } = new();

    // Precios por sucursal (SQL 160): los creados en la sucursal de la caja
    // y con qué tipo entra esta presentación (null = MENUDEO). Los usa el
    // modo sin conexión para cobrar igual que el servidor.
    [JsonPropertyName("PreciosUnidad")]
    public List<PrecioProducto> PreciosUnidad { get; set; } = new();

    [JsonPropertyName("TipoPrecioPredeterminado")]
    public string? TipoPrecioPredeterminado { get; set; }

    // Inventario de la presentación (lo usa el modo sin conexión).
    [JsonPropertyName("TieneInventarioConfigurado")]
    public bool TieneInventarioConfigurado { get; set; }

    [JsonPropertyName("ExistenciaDisponible")]
    public decimal ExistenciaDisponible { get; set; }
}