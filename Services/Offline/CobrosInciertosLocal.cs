using System;
using System.Collections.Generic;
using System.Linq;

namespace NovaCoreESDM.Services.Offline;

/// <summary>Cobro con tarjeta del que no se sabe si la terminal cobró.</summary>
public sealed class CobroIncierto
{
    /// <summary>Valor de <see cref="Terminal"/> para Mercado Pago (el servidor lleva una sola operación abierta por venta).</summary>
    public const string MercadoPago = "MERCADO_PAGO";

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>S{id} (venta del servidor) o L{uuid} (venta sin conexión).</summary>
    public string ClaveVenta { get; set; } = string.Empty;
    public decimal Importe { get; set; }

    /// <summary>Terminal a la que se mandó: solo ella puede aclarar si cobró.</summary>
    public string Terminal { get; set; } = string.Empty;

    /// <summary>Referencia del cobro cuando la terminal ya lo aprobó (falta registrarlo en la venta).</summary>
    public string Referencia { get; set; } = string.Empty;

    /// <summary>Mercado Pago: último pago que ya tenía la venta (null = no se pudo consultar).</summary>
    public int? UltimoPagoAntes { get; set; }
    public DateTime Fecha { get; set; } = DateTime.Now;
}


/// <summary>
/// Los cobros sin confirmar se guardan en la caja: tras un apagón o un
/// reinicio la venta sigue avisando y no cambia de clave en la terminal
/// (con otra clave se podría cobrar dos veces). Una venta puede tener varios.
/// </summary>
public static class CobrosInciertosLocal
{
    private const int DiasQueSeConservan = 30;

    private static string Archivo => AlmacenLocal.Ruta("cobros-inciertos.json");

    private static List<CobroIncierto> Leer() =>
        AlmacenLocal.Leer<List<CobroIncierto>>(Archivo) ?? new List<CobroIncierto>();

    public static List<CobroIncierto> Obtener(string claveVenta) =>
        Leer().Where(c => c.ClaveVenta == claveVenta).ToList();

    public static void Guardar(CobroIncierto cobro)
    {
        var lista = Leer()
            .Where(c => c.Id != cobro.Id &&
                        c.Fecha > DateTime.Now.AddDays(-DiasQueSeConservan))
            .ToList();

        lista.Add(cobro);
        Escribir(lista);
    }

    public static void Quitar(string id) =>
        Quitar(c => c.Id == id);

    public static void QuitarDeVenta(string claveVenta) =>
        Quitar(c => c.ClaveVenta == claveVenta);

    private static void Quitar(Predicate<CobroIncierto> cuales)
    {
        var lista = Leer();

        if (lista.RemoveAll(cuales) > 0)
            Escribir(lista);
    }

    private static void Escribir(List<CobroIncierto> lista)
    {
        try
        {
            AlmacenLocal.Guardar(Archivo, lista);
        }
        catch (Exception ex)
        {
            // La pantalla conserva la marca en memoria.
            Console.WriteLine($"No se pudo guardar el cobro sin confirmar: {ex.Message}");
        }
    }
}
