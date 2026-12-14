using System.Collections.Generic;

namespace NovaCoreESDM.Models.Configuration;

/// <summary>
/// Opciones de diseño del ticket.
///
/// Se guardan en:  %LocalAppData%\NovaCoreESDM\ticket-format.json
///
/// La primera vez que se imprime, el archivo se crea solo con estos
/// valores. Para "diseñar" el ticket basta con editar ese archivo con
/// el Bloc de notas y volver a imprimir (no hay que recompilar).
/// </summary>
public class TicketFormatConfiguration
{
    // Caracteres por línea.
    //   80 mm  -> 42 (o 48 según la impresora)
    //   58 mm  -> 32
    public int AnchoCaracteres { get; set; } = 42;

    public bool MostrarLogo { get; set; } = true;

    // Líneas en negritas, centradas, debajo del logo. Vacío por defecto:
    // el logo ya dice Grupo Luisfer y debajo va el nombre de la unidad operativa.
    public List<string> Encabezado { get; set; } = new();

    public bool MostrarUnidadOperativa { get; set; } = true;

    public bool MostrarCajero { get; set; } = true;

    public bool MostrarImpuestos { get; set; } = true;

    // Mensaje en negritas al final.
    public string MensajeFinal { get; set; } =
        "GRACIAS POR SU COMPRA";

    // Líneas extra centradas debajo del mensaje (promociones, leyendas, etc.)
    public List<string> Pie { get; set; } = new();

    public bool MostrarQr { get; set; } = true;

    public string TextoQr { get; set; } =
        "Escanea para facturar tu compra";

    // Un renglón debajo del QR: el plazo para facturar.
    public string TextoAvisoQr { get; set; } =
        "Tienes 24 horas para facturar tu compra";

    // Políticas de cambio o devolución al pie del ticket de venta.
    public List<string> PoliticasCambio { get; set; } = new()
    {
        "Para cambios o devoluciones es",
        "indispensable presentar este ticket."
    };

    public int LineasEnBlancoAlFinal { get; set; } = 3;

    public bool CortarPapel { get; set; } = true;

    // Caja que cobra: imprime sola el pase de cada ticket que le envían
    // con F6 (sondeo cada segundo). Se apaga por equipo desde Configuración.
    public bool ImprimirEnviosEnCaja { get; set; } = true;
}
