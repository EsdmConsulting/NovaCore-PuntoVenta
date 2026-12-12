using System.Linq;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Clientes;

public class ClientePos
{
    [JsonPropertyName("id")]
    public int Id { get; set; }

    [JsonPropertyName("codigo")]
    public string Codigo { get; set; } =
        string.Empty;

    [JsonPropertyName("nombre")]
    public string Nombre { get; set; } =
        string.Empty;

    [JsonPropertyName("rfc")]
    public string Rfc { get; set; } =
        string.Empty;

    [JsonPropertyName("dias_de_credito")]
    public int? DiasCredito { get; set; }

    [JsonPropertyName("forma_pago")]
    public string? FormaPago { get; set; }

    [JsonPropertyName("metodo_pago")]
    public string? MetodoPago { get; set; }

    [JsonPropertyName("condiciones_de_pago")]
    public string? CondicionesPago { get; set; }

    [JsonPropertyName("estatus")]
    public int Estatus { get; set; }

    [JsonPropertyName("id_empresa")]
    public int? IdEmpresa { get; set; }

    // ---- Datos fiscales y de contacto (búsqueda ampliada) ----

    [JsonPropertyName("nombre_comercial")]
    public string? NombreComercial { get; set; }

    [JsonPropertyName("regimen_fiscal")]
    public string? RegimenFiscal { get; set; }

    [JsonPropertyName("uso_cfdi")]
    public string? UsoCfdi { get; set; }

    [JsonPropertyName("codigo_postal")]
    public string? CodigoPostal { get; set; }

    [JsonPropertyName("correo")]
    public string? Correo { get; set; }

    [JsonPropertyName("telefono")]
    public string? Telefono { get; set; }

    /// <summary>RFC vacío o genérico (XAXX / XEXX): no se le puede facturar.</summary>
    [JsonIgnore]
    public bool TieneRfcGenerico =>
        string.IsNullOrWhiteSpace(Rfc) ||
        Rfc.Trim().ToUpperInvariant() is "XAXX010101000" or "XEXX010101000";

    [JsonIgnore]
    public string TextoFiscal =>
        string.Join(" · ", new[]
        {
            Rfc,
            string.IsNullOrWhiteSpace(RegimenFiscal) ? null : $"Rég. {RegimenFiscal}",
            string.IsNullOrWhiteSpace(CodigoPostal) ? null : $"CP {CodigoPostal}",
            string.IsNullOrWhiteSpace(UsoCfdi) ? null : $"Uso {UsoCfdi}"
        }.Where(t => !string.IsNullOrWhiteSpace(t)));


    // =========================================================
    // TEXTO QUE MOSTRAREMOS EN EL AUTOCOMPLETE
    // =========================================================

    [JsonIgnore]
    public string TextoMostrar =>
        Nombre;
}