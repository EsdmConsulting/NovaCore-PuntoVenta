using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace NovaCoreESDM.Models.Ventas;

/// <summary>Respuesta de GET api/pos/cuentas-transferencia (catálogo Bancos, visibles en POS).</summary>
public class CuentasTransferenciaData
{
    [JsonPropertyName("id_empresa")] public int IdEmpresa { get; set; }
    [JsonPropertyName("empresa")] public string? Empresa { get; set; }
    [JsonPropertyName("cuentas")] public List<CuentaTransferencia> Cuentas { get; set; } = new();
}


/// <summary>Cuenta bancaria de la empresa a la que el cliente transfiere.</summary>
public class CuentaTransferencia
{
    [JsonPropertyName("id")] public int Id { get; set; }
    [JsonPropertyName("banco")] public string Banco { get; set; } = string.Empty;
    [JsonPropertyName("titular")] public string? Titular { get; set; }
    [JsonPropertyName("numero_cuenta")] public string? NumeroCuenta { get; set; }
    [JsonPropertyName("clabe")] public string? Clabe { get; set; }
    [JsonPropertyName("orden")] public int Orden { get; set; }

    [JsonIgnore]
    public string TextoCuenta =>
        string.IsNullOrWhiteSpace(NumeroCuenta) ? "Cuenta: —" : $"Cuenta: {NumeroCuenta.Trim()}";

    /// <summary>CLABE en bloques para leerla en voz alta: 072 790 0107 9934 7823.</summary>
    [JsonIgnore]
    public string ClabeFormateada
    {
        get
        {
            var c = (Clabe ?? string.Empty).Replace(" ", "").Trim();
            return c.Length == 18
                ? $"{c[..3]} {c[3..6]} {c[6..10]} {c[10..14]} {c[14..]}"
                : c;
        }
    }

    [JsonIgnore]
    public bool TieneClabe => !string.IsNullOrWhiteSpace(Clabe);

    /// <summary>Para la referencia del pago y el ticket: «BANORTE ****7823».</summary>
    [JsonIgnore]
    public string TextoCorto
    {
        get
        {
            var fuente = (Clabe ?? NumeroCuenta ?? string.Empty).Replace(" ", "").Trim();
            var fin = fuente.Length > 4 ? fuente[^4..] : fuente;
            return fin.Length > 0 ? $"{Banco.Trim().ToUpperInvariant()} ****{fin}" : Banco.Trim().ToUpperInvariant();
        }
    }
}
