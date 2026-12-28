using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Cancelaciones;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Services.Cancelaciones;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.Services.Printing;
using NovaCoreESDM.Services.Ventas;
using NovaCoreESDM.Models.Ventas;

namespace NovaCoreESDM.Services.Reimpresion;

/// <summary>
/// Busca ventas y reimprime sus tickets.
///
/// NO necesita endpoints nuevos en PHP: reutiliza los de cancelaciones
///     GET api/pos/cancelaciones          (lista por fecha)
///     GET api/pos/cancelaciones/{id}     (detalle de una venta)
/// </summary>
public class ReimpresionService
{
    public const int MaximoDiasConsulta = 31;

    private readonly CancelacionesService _cancelaciones = new();
    private readonly TicketVentaService _ticketService = new();
    private readonly TerminalConfigurationService _terminalConfiguracion = new();
    private readonly PrinterConfigurationService _impresoraConfiguracion = new();
    private readonly BitacoraReimpresionService _bitacoraCentral = new();
    private readonly VentasService _ventas = new();


    // =========================================================
    // CERRAR LA AUTORIZACIÓN DE ADMINISTRADOR EN EL SERVIDOR
    // =========================================================

    public Task<bool> CerrarAutorizacionAsync() =>
        _cancelaciones.CerrarAutorizacionAsync();


    // =========================================================
    // BUSCAR VENTAS (rango de fechas + folio opcional)
    // =========================================================

    public async Task<(bool Exito, string Mensaje, List<VentaCancelacionItem> Ventas)>
        BuscarAsync(
            DateTime desde,
            DateTime hasta,
            string? folio)
    {
        if (hasta < desde)
            (desde, hasta) = (hasta, desde);

        var dias = (hasta.Date - desde.Date).Days + 1;

        if (dias > MaximoDiasConsulta)
        {
            return (
                false,
                $"El rango máximo de consulta es de {MaximoDiasConsulta} días.",
                new List<VentaCancelacionItem>());
        }

        var texto = folio?.Trim();
        var ventas = new List<VentaCancelacionItem>();

        // El endpoint consulta UN día a la vez: recorremos el rango.
        for (var dia = desde.Date; dia <= hasta.Date; dia = dia.AddDays(1))
        {
            var respuesta =
                await _cancelaciones.ObtenerVentasAsync(dia);

            if (respuesta.Res != 1)
            {
                return (
                    false,
                    respuesta.Msg ??
                    $"No fue posible consultar las ventas del {dia:dd/MM/yyyy}.",
                    new List<VentaCancelacionItem>());
            }

            if (respuesta.Data?.Ventas is not null)
                ventas.AddRange(respuesta.Data.Ventas);
        }

        // Filtro por folio (del ticket o interno) hecho aquí en el equipo.
        if (!string.IsNullOrWhiteSpace(texto))
        {
            var filtradas =
                ventas.Where(v => Coincide(v, texto)).ToList();

            // Respaldo: si no hubo coincidencia, dejamos que el servidor
            // filtre con su propio campo "folio".
            if (filtradas.Count == 0)
            {
                for (var dia = desde.Date; dia <= hasta.Date; dia = dia.AddDays(1))
                {
                    var respuesta =
                        await _cancelaciones.ObtenerVentasAsync(dia, texto);

                    if (respuesta.Res == 1 && respuesta.Data?.Ventas is not null)
                        filtradas.AddRange(respuesta.Data.Ventas);
                }
            }

            ventas = filtradas;
        }

        var ordenadas =
            ventas
                .GroupBy(v => v.Id)
                .Select(g => g.First())
                .OrderByDescending(v => $"{v.Fecha} {v.Hora}")
                .ToList();

        return (true, string.Empty, ordenadas);
    }


    private static bool Coincide(VentaCancelacionItem venta, string texto) =>
        Contiene(venta.FolioTicket, texto) ||
        Contiene(venta.Folio, texto);


    private static bool Contiene(string? valor, string texto) =>
        !string.IsNullOrWhiteSpace(valor) &&
        valor.Contains(texto, StringComparison.OrdinalIgnoreCase);


    // =========================================================
    // REIMPRIMIR
    // =========================================================
    //
    // Lanza excepción si algo falla; el ViewModel muestra el mensaje.
    // =========================================================

    public async Task<string> ReimprimirAsync(
        int idVenta,
        string autorizadoPor)
    {
        var respuesta =
            await _cancelaciones.ObtenerDetalleAsync(idVenta);

        if (respuesta.Res != 1 ||
            respuesta.Data?.Venta is null)
        {
            throw new InvalidOperationException(
                respuesta.Msg ??
                "No fue posible obtener el detalle de la venta.");
        }

        if (string.Equals(
                respuesta.Data.Venta.Estado,
                "CANCELADA",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "La venta está cancelada, no se puede reimprimir su ticket.");
        }

        var ticket =
            await ConstruirTicketAsync(
                respuesta.Data,
                autorizadoPor);

        // Factura timbrada desde la caja: la copia lleva UUID y QR del SAT.
        if (respuesta.Data.Factura is { } factura &&
            string.Equals(factura.Estado, NovaCoreESDM.Models.Facturacion.EstadoFactura.Timbrada, StringComparison.OrdinalIgnoreCase))
        {
            NovaCoreESDM.ViewModels.Ventas.VentasViewModel.AplicarFactura(ticket, new NovaCoreESDM.Models.Facturacion.ResultadoFactura
            {
                Estado = NovaCoreESDM.Models.Facturacion.EstadoFactura.Timbrada,
                Uuid = factura.Uuid,
                SerieFolio = factura.SerieFolio,
                FechaTimbrado = factura.FechaTimbrado,
                SelloCorto = factura.SelloCorto,
                UrlVerificacion = factura.UrlVerificacion
            });
        }

        var impreso = false;

        try
        {
            impreso =
                await _ticketService.ImprimirAsync(ticket);
        }
        finally
        {
            RegistrarBitacora(
                ticket.FolioTicket,
                autorizadoPor,
                impreso);
        }

        var veces = await _bitacoraCentral.RegistrarAsync(
            idVenta,
            ticket.FolioTicket,
            BitacoraReimpresionService.TipoCliente,
            autorizadoPor,
            impreso);

        if (!impreso)
        {
            throw new InvalidOperationException(
                "La impresora no confirmó la impresión del ticket.");
        }

        return $"Ticket {ticket.FolioTicket} enviado a la impresora." + TextoVeces(veces);
    }


    // =========================================================
    // REIMPRIMIR LA ORDEN DE SURTIDO (sin precios, COPIA)
    // =========================================================

    public async Task<string> ReimprimirSurtidoAsync(
        int idVenta,
        string autorizadoPor)
    {
        var respuesta =
            await _cancelaciones.ObtenerDetalleAsync(idVenta);

        if (respuesta.Res != 1 ||
            respuesta.Data?.Venta is null)
        {
            throw new InvalidOperationException(
                respuesta.Msg ??
                "No fue posible obtener el detalle de la venta.");
        }

        if (string.Equals(
                respuesta.Data.Venta.Estado,
                "CANCELADA",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "La venta está cancelada, no se puede reimprimir su orden de surtido.");
        }

        var ticket =
            await ConstruirTicketAsync(
                respuesta.Data,
                autorizadoPor);

        var envio = respuesta.Data.Envio;

        var impreso = false;

        try
        {
            impreso = await _ticketService.ImprimirSurtidoAsync(
                new TicketVentaService.DatosSurtido
                {
                    IdVenta = idVenta,
                    FolioTicket = ticket.FolioTicket,
                    NumeroPase = envio?.NumeroPase ?? string.Empty,
                    RequiereFactura = envio?.RequiereFactura ?? respuesta.Data.Venta.RequiereFactura,
                    Cliente = string.IsNullOrWhiteSpace(envio?.Cliente) ? ticket.NombreClienteImpreso : envio!.Cliente!,
                    Alias = envio?.Alias ?? string.Empty,
                    LugarEntrega = envio?.LugarEntrega ?? string.Empty,
                    Observaciones = envio?.Observaciones ?? string.Empty,
                    Caja = ticket.Caja,
                    Cajero = ticket.Cajero,
                    Vendedor = envio?.Vendedor ?? string.Empty,
                    Fecha = ticket.Fecha,
                    Productos = ticket.Productos,
                    EsReimpresion = true,
                    ReimpresoPor = autorizadoPor
                });
        }
        finally
        {
            RegistrarBitacora(
                $"{ticket.FolioTicket} (surtido)",
                autorizadoPor,
                impreso);
        }

        var veces = await _bitacoraCentral.RegistrarAsync(
            idVenta,
            ticket.FolioTicket,
            BitacoraReimpresionService.TipoSurtido,
            autorizadoPor,
            impreso);

        if (!impreso)
        {
            throw new InvalidOperationException(
                "La impresora no confirmó la impresión de la orden de surtido.");
        }

        return $"Orden de surtido {ticket.FolioTicket} enviada a la impresora (COPIA)." + TextoVeces(veces);
    }


    private static string TextoVeces(int veces) =>
        veces > 1 ? $" Es la reimpresión número {veces} de esta venta." : string.Empty;


    // =========================================================
    // ARMAR EL TICKET A PARTIR DEL DETALLE DE LA VENTA
    // =========================================================

    private async Task<TicketVenta> ConstruirTicketAsync(
        CancelacionDetalleData data,
        string autorizadoPor)
    {
        var venta = data.Venta!;

        // Completa el nombre de la unidad si la config guardada no lo tiene.
        await _terminalConfiguracion.ObtenerNombreUnidadAsync();

        var terminal =
            await _terminalConfiguracion.ObtenerConfiguracionAsync();

        // Unidad y caja: solo las conocemos por nombre si la venta
        // se hizo en ESTA caja/unidad; si no, mostramos su número.
        // Lo que se imprime bajo el logo es el origen de los productos:
        // bodega(s) de la venta; si el servidor no las manda, las de esta
        // caja (si es la misma unidad); si no, el nombre de la unidad.
        var mismaUnidad =
            terminal is not null &&
            terminal.IdUnidadOperativa == venta.IdUnidadOperativa;

        var unidad =
            !string.IsNullOrWhiteSpace(venta.BodegasNombre)
                ? venta.BodegasNombre!
                : mismaUnidad && !string.IsNullOrWhiteSpace(terminal!.BodegasNombre)
                    ? terminal.BodegasNombre!
                    : !string.IsNullOrWhiteSpace(venta.UnidadNombre)
                        ? venta.UnidadNombre!
                        : mismaUnidad
                            ? (!string.IsNullOrWhiteSpace(terminal!.UnidadNombre)
                                ? terminal.UnidadNombre
                                : terminal.UnidadCodigo)
                            : string.Empty;

        var caja =
            terminal is not null &&
            terminal.IdCaja == venta.IdCaja
                ? terminal.CodigoCaja
                : $"Caja {venta.IdCaja}";

        var productos = new List<TicketVentaDetalle>();

        foreach (var linea in data.Detalles)
        {
            // Líneas dadas de baja no deben salir en el ticket.
            if (string.Equals(linea.Estado, "CANCELADO", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(linea.Estado, "ELIMINADO", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            productos.Add(
                new TicketVentaDetalle
                {
                    Producto = linea.NombreMostrar,
                    Presentacion = linea.NombrePresentacion ?? string.Empty,
                    Cantidad = linea.CantidadComercial,
                    UnidadMedida = linea.UnidadMedida ?? string.Empty,
                    PrecioUnitario = linea.PrecioUnitario,
                    Importe = linea.TotalLinea,
                    Ubicacion = linea.Ubicacion,
                    CantidadDevuelta = linea.CantidadDevuelta,
                    ImporteDevuelto = linea.ImporteDevuelto
                });
        }

        var ticket = new TicketVenta
        {
            UnidadOperativa = unidad,

            FolioTicket =
                !string.IsNullOrWhiteSpace(venta.FolioTicket)
                    ? venta.FolioTicket!
                    : venta.Folio ?? $"VENTA-{venta.Id}",

            Uuid = venta.Uuid ?? string.Empty,

            Fecha = ParsearFechaHora(venta.Fecha, venta.Hora),

            Caja = caja,
            Cajero = NombreCajero(venta),

            Productos = productos,

            Subtotal = venta.Subtotal,
            Iva = venta.TotalIva,
            Ieps = venta.TotalIeps,
            Total = venta.Total,

            // Si no se pueden leer los pagos, se imprime solo el monto pagado.
            Pagado = venta.MontoPagado,

            ContenidoQr = TicketVenta.UrlPlataforma,

            EsReimpresion = true,
            ReimpresoPor = autorizadoPor,
            FechaReimpresion = DateTime.Now,

            // Devoluciones (DEV-…): se imprimen aparte; la venta no cambia.
            Devoluciones = (venta.Devoluciones ?? new())
                .Select(d => (d.Folio ?? string.Empty, string.IsNullOrWhiteSpace(d.Forma) ? "Efectivo" : d.Forma!, d.Importe))
                .ToList(),
            TotalNeto = venta.TieneDevoluciones
                ? venta.TotalNeto ?? Math.Max(0m, venta.Total - venta.TotalDevuelto)
                : null
        };

        await AgregarFormasDePagoAsync(ticket, venta.Id);

        // Nota a crédito: sin FormaPago el ticket sale como «TICKET DE VENTA»
        // de contado, sin bloque de crédito ni firma. Se usa tipo_venta si
        // el servidor lo manda; si no, se deduce (sin pagos y nada pagado).
        if (EsVentaCredito(venta, ticket))
            ticket.FormaPago = "Crédito";

        return ticket;
    }


    // =========================================================
    // FORMAS DE PAGO DE LA VENTA (GET api/pos/ventas/{id}/pagos)
    // =========================================================
    //
    // Desglose como en el ticket original: efectivo, tarjeta (con
    // autorización y terminación), transferencia y saldo. Solo pagos
    // vigentes (APLICADO). Si falla la consulta, queda «Pagado:».
    // =========================================================

    private const int FormaPagoSaldo = 5;

    private static bool EsVentaCredito(VentaCancelacionDetalle venta, TicketVenta ticket)
    {
        if (!string.IsNullOrWhiteSpace(venta.TipoVenta))
            return string.Equals(venta.TipoVenta.Trim(), "CREDITO", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(venta.TipoVenta.Trim(), "CRÉDITO", StringComparison.OrdinalIgnoreCase);

        var hayPagos =
            ticket.Efectivo > 0m ||
            ticket.Tarjeta > 0m ||
            ticket.Transferencia > 0m ||
            ticket.PagadoConSaldo > 0m ||
            ticket.OtrosPagos.Count > 0;

        return venta.MontoPagado == 0m && venta.Total > 0m && !hayPagos;
    }

    private static readonly System.Text.RegularExpressions.Regex Terminacion =
        new(@"(?<!\*)\*{4}(\d{4})", System.Text.RegularExpressions.RegexOptions.Compiled);

    private async Task AgregarFormasDePagoAsync(TicketVenta ticket, int idVenta)
    {
        if (idVenta <= 0)
            return;

        try
        {
            var respuesta = await _ventas.ObtenerPagosVentaAsync(idVenta);

            if (respuesta.Res != 1 || respuesta.Data is null)
                return;

            foreach (var pago in respuesta.Data.Pagos.Where(p => p.EsVigente && p.Importe > 0m))
            {
                switch (pago.IdFormaPago)
                {
                    case FormasPagoPos.Efectivo:
                        ticket.Efectivo += pago.Importe;
                        break;

                    case FormasPagoPos.TarjetaCredito:
                    case FormasPagoPos.TarjetaDebito:
                        ticket.Tarjeta += pago.Importe;
                        ticket.PagosTarjeta.Add(PagoTarjeta(pago));
                        break;

                    case FormasPagoPos.Transferencia:
                        ticket.Transferencia += pago.Importe;
                        if (pago.EsDeposito)
                            ticket.Deposito += pago.Importe;
                        var (cuenta, cliente) = NovaCoreESDM.Models.Ventas.TransferenciaReferencia.Separar(pago.Referencia);
                        if (cuenta.Length > 0 && !ticket.CuentasTransferencia.Contains(cuenta))
                            ticket.CuentasTransferencia.Add(cuenta);
                        if (cliente.Length > 0 && !ticket.ClientesTransferencia.Contains(cliente))
                            ticket.ClientesTransferencia.Add(cliente);
                        break;

                    case FormaPagoSaldo:
                        ticket.PagadoConSaldo += pago.Importe;
                        break;

                    default:
                        ticket.OtrosPagos.Add((pago.FormaPago, pago.Importe));
                        break;
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Reimpresión: no se pudieron leer los pagos de la venta {idVenta}: {ex.Message}");
        }
    }


    // Referencia guardada al cobrar: «BBVA AFIL ***8793 · TARJETA ****4821
    // (TERMINAL EXTERNA)» o «NOMBRE REF 123 TARJ ****4821».
    private static TicketPagoTarjeta PagoTarjeta(PagoVenta pago)
    {
        var referencia = (pago.Referencia ?? string.Empty).Trim();
        var separador = referencia.IndexOf(" · ", StringComparison.Ordinal);

        var coincidencias = Terminacion.Matches(referencia);

        return new TicketPagoTarjeta
        {
            Terminal = separador > 0 ? referencia[..separador].Trim() : string.Empty,
            Autorizacion = (pago.Autorizacion ?? string.Empty).Trim(),
            // La última terminación es la de la tarjeta (la primera puede ser la afiliación).
            UltimosDigitos = coincidencias.Count > 0 ? coincidencias[^1].Groups[1].Value : string.Empty,
            EsDebito = pago.IdFormaPago == FormasPagoPos.TarjetaDebito,
            Importe = pago.Importe
        };
    }


    // El servidor solo manda el correo en usuario_registro. Preferimos un
    // nombre si el servidor lo manda; si la venta es del usuario en sesión
    // usamos su nombre registrado; en último caso, el correo.
    private static string NombreCajero(VentaCancelacionDetalle venta)
    {
        if (!string.IsNullOrWhiteSpace(venta.NombreUsuario))
            return venta.NombreUsuario!;

        if (venta.IdUsuario > 0 &&
            venta.IdUsuario == PosSession.IdUsuario &&
            !string.IsNullOrWhiteSpace(PosSession.NombreUsuario))
        {
            return PosSession.NombreUsuario;
        }

        return venta.UsuarioRegistro ?? string.Empty;
    }


    private static DateTime ParsearFechaHora(string? fecha, string? hora)
    {
        // Algunos servidores mandan la fecha ya con hora incluida.
        var texto =
            !string.IsNullOrWhiteSpace(fecha) && fecha.Contains(':')
                ? fecha
                : $"{fecha} {hora}".Trim();

        return DateTime.TryParse(
            texto,
            CultureInfo.InvariantCulture,
            DateTimeStyles.None,
            out var resultado)
            ? resultado
            : DateTime.Now;
    }


    // =========================================================
    // BITÁCORA LOCAL DE REIMPRESIONES
    // %LocalAppData%\NovaCoreESDM\reimpresiones.log
    // =========================================================

    private void RegistrarBitacora(
        string folio,
        string autorizadoPor,
        bool impreso)
    {
        try
        {
            Directory.CreateDirectory(
                PrinterConfigurationService.DirectorioDatos);

            var ruta =
                Path.Combine(
                    PrinterConfigurationService.DirectorioDatos,
                    "reimpresiones.log");

            var linea =
                $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}" +
                $" | ticket={folio}" +
                $" | autorizo={autorizadoPor}" +
                $" | sesion={PosSession.NombreUsuario}" +
                $" | caja={PosSession.CodigoCaja}" +
                $" | impresora={_impresoraConfiguracion.ObtenerNombreImpresora()}" +
                $" | impreso={impreso}" +
                Environment.NewLine;

            File.AppendAllText(ruta, linea);
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"No fue posible escribir la bitácora de reimpresiones: {ex.Message}");
        }
    }
}
