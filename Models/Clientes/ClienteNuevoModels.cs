using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace NovaCoreESDM.Models.Clientes;

/// <summary>Alta de cliente desde el POS (POST api/pos/clientes) para poder facturarle.</summary>
public class NuevoClienteRequest
{
    [JsonPropertyName("uuid_operacion")] public string UuidOperacion { get; set; } = Guid.NewGuid().ToString();
    [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
    [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
    [JsonPropertyName("nombre")] public string Nombre { get; set; } = string.Empty;
    [JsonPropertyName("rfc")] public string Rfc { get; set; } = string.Empty;
    [JsonPropertyName("regimen_fiscal")] public string RegimenFiscal { get; set; } = string.Empty;
    [JsonPropertyName("codigo_postal")] public string CodigoPostal { get; set; } = string.Empty;
    [JsonPropertyName("uso_cfdi")] public string UsoCfdi { get; set; } = string.Empty;
    [JsonPropertyName("correo")] public string? Correo { get; set; }
    [JsonPropertyName("telefono")] public string? Telefono { get; set; }
}


/// <summary>Régimen fiscal del SAT. Persona: M = moral, F = física, A = ambas.</summary>
public class RegimenFiscalSat
{
    [JsonPropertyName("clave")] public string Clave { get; set; } = string.Empty;
    [JsonPropertyName("descripcion")] public string Descripcion { get; set; } = string.Empty;
    [JsonPropertyName("persona")] public string Persona { get; set; } = "A";

    [JsonIgnore] public string Texto => $"{Clave} · {Descripcion}";

    public bool Aplica(bool personaMoral) =>
        Persona == "A" || Persona == (personaMoral ? "M" : "F");
}


/// <summary>Uso de CFDI y los regímenes con los que se puede usar.</summary>
public class UsoCfdiSat
{
    [JsonPropertyName("clave")] public string Clave { get; set; } = string.Empty;
    [JsonPropertyName("descripcion")] public string Descripcion { get; set; } = string.Empty;
    [JsonPropertyName("regimenes")] public List<string> Regimenes { get; set; } = new();

    [JsonIgnore] public string Texto => $"{Clave} · {Descripcion}";
}


public class CatalogosFiscales
{
    [JsonPropertyName("regimenes")] public List<RegimenFiscalSat> Regimenes { get; set; } = new();
    [JsonPropertyName("usos")] public List<UsoCfdiSat> Usos { get; set; } = new();


    // RFC de persona moral = 12 caracteres; física = 13.
    private static readonly Regex FormatoRfc = new(@"^[A-ZÑ&]{3,4}\d{6}[A-Z0-9]{3}$", RegexOptions.CultureInvariant);

    public static bool RfcValido(string rfc) => FormatoRfc.IsMatch(rfc);

    public static bool EsRfcGenerico(string rfc) => rfc is "XAXX010101000" or "XEXX010101000";


    /// <summary>
    /// Catálogos del SAT para CFDI 4.0 (c_RegimenFiscal y c_UsoCFDI). Se usan
    /// si el servidor no manda los suyos; el servidor vuelve a validar todo.
    /// </summary>
    public static CatalogosFiscales Sat()
    {
        var regimenes = new List<RegimenFiscalSat>
        {
            new() { Clave = "601", Descripcion = "General de Ley Personas Morales", Persona = "M" },
            new() { Clave = "603", Descripcion = "Personas Morales con Fines no Lucrativos", Persona = "M" },
            new() { Clave = "605", Descripcion = "Sueldos y Salarios e Ingresos Asimilados a Salarios", Persona = "F" },
            new() { Clave = "606", Descripcion = "Arrendamiento", Persona = "F" },
            new() { Clave = "607", Descripcion = "Enajenación o Adquisición de Bienes", Persona = "F" },
            new() { Clave = "608", Descripcion = "Demás ingresos", Persona = "F" },
            new() { Clave = "610", Descripcion = "Residentes en el Extranjero sin Establecimiento Permanente", Persona = "A" },
            new() { Clave = "611", Descripcion = "Ingresos por Dividendos (socios y accionistas)", Persona = "F" },
            new() { Clave = "612", Descripcion = "Personas Físicas con Actividades Empresariales y Profesionales", Persona = "F" },
            new() { Clave = "614", Descripcion = "Ingresos por intereses", Persona = "F" },
            new() { Clave = "615", Descripcion = "Ingresos por obtención de premios", Persona = "F" },
            new() { Clave = "616", Descripcion = "Sin obligaciones fiscales", Persona = "F" },
            new() { Clave = "620", Descripcion = "Sociedades Cooperativas de Producción", Persona = "M" },
            new() { Clave = "621", Descripcion = "Incorporación Fiscal", Persona = "F" },
            new() { Clave = "622", Descripcion = "Actividades Agrícolas, Ganaderas, Silvícolas y Pesqueras", Persona = "M" },
            new() { Clave = "623", Descripcion = "Opcional para Grupos de Sociedades", Persona = "M" },
            new() { Clave = "624", Descripcion = "Coordinados", Persona = "M" },
            new() { Clave = "625", Descripcion = "Actividades Empresariales a través de Plataformas Tecnológicas", Persona = "F" },
            new() { Clave = "626", Descripcion = "Régimen Simplificado de Confianza", Persona = "A" }
        };

        string[] empresariales = { "601", "603", "606", "612", "620", "621", "622", "623", "624", "625", "626" };
        string[] deducciones = { "605", "606", "608", "611", "612", "614", "607", "615", "625" };
        var todos = regimenes.Select(r => r.Clave).ToArray();

        UsoCfdiSat Uso(string clave, string descripcion, string[] aplica) =>
            new() { Clave = clave, Descripcion = descripcion, Regimenes = aplica.ToList() };

        var usos = new List<UsoCfdiSat>
        {
            Uso("G01", "Adquisición de mercancías", empresariales),
            Uso("G02", "Devoluciones, descuentos o bonificaciones", empresariales),
            Uso("G03", "Gastos en general", empresariales),
            Uso("I01", "Construcciones", empresariales),
            Uso("I02", "Mobiliario y equipo de oficina por inversiones", empresariales),
            Uso("I03", "Equipo de transporte", empresariales),
            Uso("I04", "Equipo de cómputo y accesorios", empresariales),
            Uso("I05", "Dados, troqueles, moldes, matrices y herramental", empresariales),
            Uso("I06", "Comunicaciones telefónicas", empresariales),
            Uso("I07", "Comunicaciones satelitales", empresariales),
            Uso("I08", "Otra maquinaria y equipo", empresariales),
            Uso("D01", "Honorarios médicos, dentales y gastos hospitalarios", deducciones),
            Uso("D02", "Gastos médicos por incapacidad o discapacidad", deducciones),
            Uso("D03", "Gastos funerales", deducciones),
            Uso("D04", "Donativos", deducciones),
            Uso("D05", "Intereses reales por créditos hipotecarios (casa habitación)", deducciones),
            Uso("D06", "Aportaciones voluntarias al SAR", deducciones),
            Uso("D07", "Primas por seguros de gastos médicos", deducciones),
            Uso("D08", "Gastos de transportación escolar obligatoria", deducciones),
            Uso("D09", "Depósitos en cuentas para el ahorro o planes de pensiones", deducciones),
            Uso("D10", "Pagos por servicios educativos (colegiaturas)", deducciones),
            Uso("S01", "Sin efectos fiscales", todos)
        };

        return new CatalogosFiscales { Regimenes = regimenes, Usos = usos };
    }
}
