using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.CobroTickets;

/// <summary>
/// Cajas que solo venden y envían el ticket a otra caja de la sucursal
/// para cobrarlo. Todo necesita internet.
/// </summary>
public class CobroTicketsService
{
    private const string SinConexion =
        "No hay conexión con el servidor. Enviar y cobrar tickets de otras cajas necesita internet.";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    /// <summary>Cajas normales de la sucursal con turno abierto.</summary>
    public Task<RespuestaCobroTickets<List<CajaCobro>>> ObtenerCajasCobroAsync() =>
        GetAsync<List<CajaCobro>>($"api/pos/cajas/cobro?id_caja={PosSession.IdCaja}", "cajas de cobro");


    public Task<RespuestaCobroTickets<VentaEnviada>> EnviarAsync(int idVenta, int idCajaDestino, DatosPedidoEnvio? datos = null)
    {
        var request = new EnviarVentaRequest { IdCajaDestino = idCajaDestino };
        datos?.LlenarRequest(request);

        return PostAsync<VentaEnviada>(
            $"api/pos/ventas/{idVenta}/enviar",
            request,
            "enviar el ticket");
    }


    /// <summary>Clientes de mostrador de la unidad operativa de la caja (no tm_clientes).</summary>
    public Task<RespuestaCobroTickets<List<ClienteMostrador>>> BuscarClientesMostradorAsync(string texto) =>
        GetAsync<List<ClienteMostrador>>(
            $"api/pos/clientes-mostrador?q={Uri.EscapeDataString(texto)}&id_caja={PosSession.IdCaja}",
            "clientes de mostrador",
            silencioso: true);


    /// <summary>Tickets enviados a esta caja, sin cobrar.</summary>
    public Task<RespuestaCobroTickets<List<TicketEnviado>>> ObtenerEnviadasAsync() =>
        GetAsync<List<TicketEnviado>>($"api/pos/ventas/enviadas?id_caja={PosSession.IdCaja}", "tickets enviados");


    /// <summary>F7: guarda la venta como pedido por anticipado (SQL 235).</summary>
    public Task<RespuestaCobroTickets<VentaEnviada>> GuardarPedidoAnticipadoAsync(int idVenta, PedidoAnticipadoRequest request) =>
        PostAsync<VentaEnviada>($"api/pos/ventas/{idVenta}/pedido-anticipado", request, "guardar el pedido");


    /// <summary>Bandeja de pedidos por anticipado de la sucursal (SQL 235).</summary>
    public Task<RespuestaCobroTickets<List<TicketEnviado>>> ObtenerPedidosAnticipadosAsync() =>
        GetAsync<List<TicketEnviado>>($"api/pos/ventas/pedidos-anticipados?id_caja={PosSession.IdCaja}", "pedidos por anticipado", silencioso: true);


    /// <summary>Tickets enviados a esta caja que aún no se imprimen aquí (SQL 234).</summary>
    public Task<RespuestaCobroTickets<List<TicketEnviado>>> PorImprimirAsync() =>
        GetAsync<List<TicketEnviado>>($"api/pos/ventas/por-imprimir?id_caja={PosSession.IdCaja}", "tickets por imprimir", silencioso: true);


    /// <summary>marcar: lo aparta para imprimirlo (solo una estación lo logra); liberar: falló la impresión.</summary>
    public Task<RespuestaCobroTickets<object>> ImpresoCajaAsync(int idVenta, bool marcar) =>
        PostAsync<object>(
            $"api/pos/ventas/{idVenta}/impreso-caja",
            new ImpresoCajaRequest { IdCaja = PosSession.IdCaja, Accion = marcar ? "marcar" : "liberar" },
            "marcar el pase como impreso");


    /// <summary>La caja que cobra abre el ticket (pasa a su turno como venta en curso).</summary>
    /// <summary>
    /// Con el pase escaneado va a ventas/tomar {codigo_pase} (el servidor
    /// acepta «PASE-123», «pase-123» o «123»); con el id, a ventas/{id}/tomar.
    /// </summary>
    public Task<RespuestaCobroTickets<VentaTomada>> TomarAsync(int idVenta, string? codigoPase = null, bool aparte = false) =>
        PostAsync<VentaTomada>(
            string.IsNullOrWhiteSpace(codigoPase)
                ? $"api/pos/ventas/{idVenta}/tomar"
                : "api/pos/ventas/tomar",
            new TomarVentaRequest
            {
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                CodigoPase = string.IsNullOrWhiteSpace(codigoPase) ? null : codigoPase.Trim(),
                Modo = aparte ? "cobro" : null
            },
            "abrir el ticket");


    /// <summary>El cajero cerró el cobro sin pagar: el ticket vuelve a «Cobro de tickets».</summary>
    public Task<RespuestaCobroTickets<object>> DevolverAsync(int idVenta) =>
        PostAsync<object>(
            $"api/pos/ventas/{idVenta}/devolver",
            new DevolverVentaRequest { IdCaja = PosSession.IdCaja },
            "regresar el ticket a la lista");


    public Task<RespuestaCobroTickets<object>> CancelarEnvioAsync(int idVenta, string motivo, int? idUsuarioAutoriza) =>
        PostAsync<object>(
            $"api/pos/ventas/{idVenta}/cancelar-envio",
            new CancelarEnvioRequest
            {
                Motivo = motivo,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                IdUsuarioAutoriza = idUsuarioAutoriza
            },
            "cancelar el ticket");


    /// <summary>
    /// «PASE-123» o «PASE-123-7» (reenvío de una nota regresada) → 123
    /// (0 si no es un pase). El código completo se manda al servidor, que
    /// sabe si ese papel es el vigente.
    /// </summary>
    public static int IdVentaDePase(string? codigo)
    {
        var texto = codigo?.Trim().ToUpperInvariant() ?? string.Empty;

        if (!texto.StartsWith("PASE-", StringComparison.Ordinal))
            return 0;

        var resto = texto[5..];
        var guion = resto.IndexOf('-');
        if (guion > 0)
            resto = resto[..guion];

        return int.TryParse(resto, out var id) && id > 0 ? id : 0;
    }


    // =========================================================
    // NOTAS ENVIADAS: REGRESAR A LA CAJA QUE LA ENVIÓ Y EDITAR
    // =========================================================

    /// <summary>Notas que envió ESTA caja (sin cobrar o de hoy), con su estado.</summary>
    public Task<RespuestaCobroTickets<List<MiEnvio>>> MisEnviosAsync() =>
        GetAsync<List<MiEnvio>>($"api/pos/ventas/mis-envios?id_caja={PosSession.IdCaja}", "tus notas enviadas");

    /// <summary>
    /// La nota vuelve a la caja que la envió (el pase deja de servir). Con
    /// abrir=true (solo la caja que la envió) además queda como su venta en curso.
    /// </summary>
    public Task<RespuestaCobroTickets<NotaRegresada>> RegresarAsync(int idVenta, string? motivo, bool abrir) =>
        PostAsync<NotaRegresada>(
            $"api/pos/ventas/{idVenta}/regresar",
            new RegresarNotaRequest
            {
                IdCaja = PosSession.IdCaja,
                Motivo = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
                Abrir = abrir ? true : null,
                IdTurno = abrir ? PosSession.IdTurno : null
            },
            "regresar la nota");

    /// <summary>Abre como venta en curso una nota que ya se había regresado.</summary>
    public Task<RespuestaCobroTickets<NotaRegresada>> RetomarAsync(int idVenta) =>
        PostAsync<NotaRegresada>(
            $"api/pos/ventas/{idVenta}/retomar",
            new RegresarNotaRequest { IdCaja = PosSession.IdCaja, IdTurno = PosSession.IdTurno },
            "abrir la nota para editarla");


    // =========================================================

    private static async Task<RespuestaCobroTickets<T>> GetAsync<T>(string ruta, string que, bool silencioso = false)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(silencioso ? 8 : 20));
            using var response = await ApiClient.Http.GetAsync(ruta, limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            // El sondeo de cada segundo solo se escribe en la consola si trae algo o falla.
            if (!silencioso || !response.IsSuccessStatusCode || !contenido.Contains("\"total\":0"))
                Console.WriteLine($"RESPUESTA API COBRO TICKETS GET {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el cobro de tickets de otras cajas."
                    : $"El servidor respondió {(int)response.StatusCode} al consultar {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(SinConexion);
        }
    }


    private static async Task<RespuestaCobroTickets<T>> PostAsync<T>(string ruta, object cuerpo, string que)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            using var response = await ApiClient.Http.PostAsJsonAsync(ruta, cuerpo, limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API COBRO TICKETS POST {ruta} ({(int)response.StatusCode}): {contenido}");

            return Leer<T>(contenido) ?? Fallo<T>(
                (int)response.StatusCode == 404
                    ? "El servidor todavía no tiene el cobro de tickets de otras cajas."
                    : $"El servidor respondió {(int)response.StatusCode} al {que}.");
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
            return Fallo<T>(SinConexion);
        }
    }


    private static RespuestaCobroTickets<T> Fallo<T>(string mensaje) =>
        new() { Res = 0, Msg = mensaje };


    private static RespuestaCobroTickets<T>? Leer<T>(string contenido)
    {
        var inicio = contenido.IndexOf('{');
        if (inicio < 0)
            return null;

        try
        {
            return JsonSerializer.Deserialize<RespuestaCobroTickets<T>>(contenido[inicio..], Opciones);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or NotSupportedException)
        {
            // Respuesta que no se puede leer: se trata como fallo, nunca cierra la app.
            Console.WriteLine($"No se pudo leer la respuesta ({typeof(T).Name}): {ex.Message}");
            return null;
        }
    }
}
