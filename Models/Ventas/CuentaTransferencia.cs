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


/// <summary>
/// Referencia del pago por transferencia: «BBVA ****1234 · Cliente: JUAN PÉREZ».
/// El servidor la guarda tal cual (varchar 100); la reimpresión la separa.
/// </summary>
public static class TransferenciaReferencia
{
    private const string Marca = "Cliente: ";
    private const int Largo = 100;

    public static string Armar(string? cuenta, string? cliente)
    {
        cuenta = (cuenta ?? string.Empty).Trim();
        cliente = (cliente ?? string.Empty).Trim();

        if (cliente.Length == 0)
            return cuenta.Length > Largo ? cuenta[..Largo] : cuenta;

        var prefijo = cuenta.Length > 0 ? $"{cuenta} · {Marca}" : Marca;

        if (prefijo.Length + cliente.Length > Largo)
            cliente = cliente[..System.Math.Max(0, Largo - prefijo.Length)].Trim();

        return prefijo + cliente;
    }

    public static (string Cuenta, string Cliente) Separar(string? referencia)
    {
        referencia = (referencia ?? string.Empty).Trim();

        var i = referencia.IndexOf(Marca, System.StringComparison.Ordinal);

        if (i < 0)
            return (referencia, string.Empty);

        var cuenta = referencia[..i].Trim().TrimEnd('·').Trim();
        return (cuenta, referencia[(i + Marca.Length)..].Trim());
    }
}
