using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Productos;

/// <summary>Respuesta de GET api/pos/productos/existencias (teclado SAN, F9).</summary>
public class ExistenciasBodegaResponse
{
    [JsonPropertyName("res")] public int Res { get; set; }
    [JsonPropertyName("msg")] public string Msg { get; set; } = string.Empty;
    [JsonPropertyName("producto")] public string Producto { get; set; } = string.Empty;
    [JsonPropertyName("codigo")] public string Codigo { get; set; } = string.Empty;
    [JsonPropertyName("presentacion")] public string Presentacion { get; set; } = string.Empty;
    [JsonPropertyName("unidad_medida")] public string UnidadMedida { get; set; } = string.Empty;
    [JsonPropertyName("data")] public List<ExistenciaBodega> Data { get; set; } = new();
}


public class ExistenciaBodega
{
    [JsonPropertyName("id_unidad_operativa")] public int IdUnidadOperativa { get; set; }
    [JsonPropertyName("codigo")] public string Codigo { get; set; } = string.Empty;
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("existencia")] public decimal Existencia { get; set; }
    [JsonPropertyName("apartada")] public decimal Apartada { get; set; }
    [JsonPropertyName("disponible")] public decimal Disponible { get; set; }
    [JsonPropertyName("es_de_esta_caja")] public bool EsDeEstaCaja { get; set; }

    public string TextoBodega => string.IsNullOrWhiteSpace(Codigo) ? Nombre : $"{Codigo} · {Nombre}";
    public string TextoExistencia => Existencia.ToString("#,##0.###");
    public string TextoApartada => Apartada.ToString("#,##0.###");
    public string TextoDisponible => Disponible.ToString("#,##0.###");
    public bool SinDisponible => Disponible <= 0;
}
