using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NovaCoreESDM.Models.Tickets;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Printing;

namespace NovaCoreESDM.Services.CobroTickets;

/// <summary>
/// Caja que cobra: en cuanto una caja que solo vende le envía un ticket
/// (F6), imprime aquí el «ticket de pre-venta» sin que nadie toque nada.
///
/// Sondea api/pos/ventas/por-imprimir cada segundo. Por cada ticket lo
/// aparta en el servidor (marcar: solo una estación lo logra, aunque haya
/// dos POS abiertos en la misma caja), imprime y, si la impresora falla,
/// lo libera para reintentar. Al volver la conexión salen solos los
/// pendientes de los últimos 30 minutos (ventana del servidor).
/// </summary>
public static class ImpresionAutomaticaCaja
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan EsperaSinServidor = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan EsperaTrasFallo = TimeSpan.FromSeconds(15);

    private static readonly CobroTicketsService Servicio = new();
    private static readonly PrinterConfigurationService Impresora = new();
    private static readonly TicketFormatConfigurationService Formato = new();

    private static CancellationTokenSource? _cts;
    private static DateTime _pausaHasta = DateTime.MinValue;

    /// <summary>Se imprimió al menos un pase nuevo (para refrescar «Cobro de tickets»).</summary>
    public static event Action? Imprimio;


    public static void Iniciar()
    {
        if (_cts is not null)
            return;

        _cts = new CancellationTokenSource();
        var token = _cts.Token;

        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    await RevisarAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Impresión automática en caja: {ex.Message}");
                    _pausaHasta = DateTime.Now + EsperaTrasFallo;
                }

                try { await Task.Delay(Intervalo, token); }
                catch (OperationCanceledException) { }
            }
        }, token);
    }


    public static void Detener()
    {
        _cts?.Cancel();
        _cts = null;
    }


    private static bool Aplica()
    {
        if (DateTime.Now < _pausaHasta)
            return false;

        if (PosSession.IdCaja <= 0 || !PosSession.TieneTurnoActivo || PosSession.CajaSoloVende)
            return false;

        if (!ConexionService.EstaEnLinea)
            return false;

        if (string.IsNullOrWhiteSpace(Impresora.ObtenerNombreImpresora()))
            return false;

        return Formato.Obtener().ImprimirEnviosEnCaja;
    }


    private static async Task RevisarAsync()
    {
        if (!Aplica())
            return;

        var r = await Servicio.PorImprimirAsync();

        if (!r.Ok)
        {
            // Servidor sin la ruta (404) o caído: no insistir cada segundo.
            _pausaHasta = DateTime.Now + EsperaTrasFallo;
            return;
        }

        if (r.Disponible != true)
        {
            // Falta el SQL 234 en el servidor.
            _pausaHasta = DateTime.Now + EsperaSinServidor;
            return;
        }

        var hubo = false;

        foreach (var ticket in r.Data ?? new List<TicketEnviado>())
        {
            var marca = await Servicio.ImpresoCajaAsync(ticket.IdVenta, marcar: true);
            if (!marca.Ok || marca.Marcado != true)
                continue;   // ya lo imprimió otra estación

            bool impreso;
            try
            {
                impreso = await new TicketVentaService().ImprimirPaseAsync(Datos(ticket));
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se pudo imprimir el pase {ticket.NumeroPase}: {ex.Message}");
                impreso = false;
            }

            if (!impreso)
            {
                await Servicio.ImpresoCajaAsync(ticket.IdVenta, marcar: false);
                _pausaHasta = DateTime.Now + EsperaTrasFallo;
                break;
            }

            hubo = true;
        }

        if (hubo)
            Imprimio?.Invoke();
    }


    private static TicketVentaService.DatosPase Datos(TicketEnviado t)
    {
        var fecha = DateTime.TryParseExact(t.FechaEnvio, "yyyy-MM-dd HH:mm:ss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f
            : DateTime.Now;

        return new TicketVentaService.DatosPase
        {
            CopiaCaja = true,
            NumeroPase = t.NumeroPase,
            CodigoPase = t.CodigoPase,
            CajaDestino = PosSession.CodigoCaja ?? string.Empty,
            CajaOrigen = t.CajaOrigen?.Codigo ?? string.Empty,
            Vendedor = t.Vendedor ?? string.Empty,
            Cliente = t.Cliente ?? string.Empty,
            Alias = t.Alias ?? string.Empty,
            LugarEntrega = t.LugarEntrega ?? string.Empty,
            RequiereFactura = t.RequiereFactura,
            Total = t.Total,
            Fecha = fecha,
            NumeroArticulos = t.Productos,
            Productos = t.Detalles
                .Select(x => new TicketVentaDetalle
                {
                    Codigo = x.Codigo,
                    Producto = x.Producto ?? string.Empty,
                    Presentacion = x.Presentacion ?? string.Empty,
                    UnidadMedida = x.UnidadMedida ?? string.Empty,
                    Cantidad = x.Cantidad,
                    PrecioUnitario = x.PrecioUnitario,
                    Importe = x.Importe
                })
                .ToList()
        };
    }
}
