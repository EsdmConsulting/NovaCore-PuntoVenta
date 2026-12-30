using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Auth;
using NovaCoreESDM.Services.Ventas;

namespace NovaCoreESDM.Services.Offline;

/// <summary>
/// Cola de ventas hechas sin internet:
///  - borrador-{caja}.json  → la venta que se está capturando (se recupera tras un apagón)
///  - pendientes/*.json     → ventas cobradas que faltan por enviar
///  - enviadas/*.json       → ventas ya recibidas por el servidor (historial)
/// Cuando hay internet las envía solas, en orden, una por una.
/// </summary>
public static class VentasPendientesService
{
    private static readonly SemaphoreSlim _enviando = new(1, 1);
    private static Timer? _temporizador;

    /// <summary>Se dispara (en segundo plano) cuando cambia la cola.</summary>
    public static event Action? CambioCola;

    /// <summary>Se dispara cuando el servidor rechaza una venta.</summary>
    public static event Action<VentaOffline>? VentaRechazada;

    /// <summary>
    /// Se dispara (en segundo plano) cuando una venta se envió pero el servidor
    /// mandó avisos (por ejemplo, EXISTENCIA_INSUFICIENTE: se vendió sin existencia).
    /// </summary>
    public static event Action<VentaOffline>? VentaEnviadaConAvisos;

    public static bool EstaEnviando { get; private set; }

    public static string UltimoResultado { get; private set; } = string.Empty;


    private static string CarpetaPendientes => Carpeta("pendientes");
    private static string CarpetaEnviadas => Carpeta("enviadas");

    private static string Carpeta(string nombre)
    {
        var ruta = Path.Combine(AlmacenLocal.Directorio, nombre);
        Directory.CreateDirectory(ruta);
        return ruta;
    }

    private static string NombreArchivo(VentaOffline venta) =>
        $"{venta.FechaCreacion:yyyyMMdd-HHmmssfff}-{venta.Uuid}.json";

    private static string RutaPendiente(VentaOffline venta) =>
        Path.Combine(CarpetaPendientes, NombreArchivo(venta));


    // =========================================================
    // COPIA EN MEMORIA DE LA COLA
    // =========================================================
    //
    // Leer y abrir cada archivo de la cola en cada consulta congelaba la
    // pantalla sin conexión (la existencia local se calcula al agregar cada
    // producto). La cola se lee del disco una sola vez y después se mantiene
    // al día en cada cambio (encolar, enviar, cancelar, rechazar, reintentar).

    private static readonly object _candadoCache = new();
    private static SortedDictionary<string, VentaOffline>? _cachePendientes;
    private static Dictionary<string, VentaOffline>? _cacheEnviadas;

    /// <summary>Carga la cola la primera vez. Llamar dentro de lock (_candadoCache).</summary>
    private static void AsegurarCache()
    {
        if (_cachePendientes is not null && _cacheEnviadas is not null)
            return;

        var pendientes = new SortedDictionary<string, VentaOffline>(StringComparer.Ordinal);
        foreach (var archivo in Directory.EnumerateFiles(CarpetaPendientes, "*.json"))
        {
            if (AlmacenLocal.Leer<VentaOffline>(archivo) is { } venta)
                pendientes[Path.GetFileName(archivo)] = venta;
        }

        var enviadas = new Dictionary<string, VentaOffline>(StringComparer.Ordinal);
        foreach (var archivo in Directory.EnumerateFiles(CarpetaEnviadas, "*.json"))
        {
            if (AlmacenLocal.Leer<VentaOffline>(archivo) is { } venta)
                enviadas[Path.GetFileName(archivo)] = venta;
        }

        _cachePendientes = pendientes;
        _cacheEnviadas = enviadas;
    }

    /// <summary>Guarda la venta pendiente en disco y en la copia en memoria.</summary>
    private static void GuardarPendiente(VentaOffline venta)
    {
        lock (_candadoCache)
        {
            AlmacenLocal.Guardar(RutaPendiente(venta), venta);
            if (_cachePendientes is not null)
                _cachePendientes[NombreArchivo(venta)] = venta;
        }
    }

    /// <summary>Pasa la venta de pendientes a enviadas (disco y memoria).</summary>
    private static void MoverAEnviadas(VentaOffline venta)
    {
        lock (_candadoCache)
        {
            var nombre = NombreArchivo(venta);
            AlmacenLocal.Guardar(Path.Combine(CarpetaEnviadas, nombre), venta);
            AlmacenLocal.Borrar(RutaPendiente(venta));

            _cachePendientes?.Remove(nombre);
            if (_cacheEnviadas is not null)
                _cacheEnviadas[nombre] = venta;
        }
    }

    private static List<VentaOffline> CopiaPendientes()
    {
        lock (_candadoCache)
        {
            AsegurarCache();
            return _cachePendientes!.Values.ToList();
        }
    }

    private static List<VentaOffline> CopiaTodas()
    {
        lock (_candadoCache)
        {
            AsegurarCache();
            return _cachePendientes!.Values.Concat(_cacheEnviadas!.Values).ToList();
        }
    }

    /// <summary>Envía la cola en segundo plano (nunca en el hilo de la pantalla).</summary>
    private static void LanzarEnvio()
    {
        if (!ConexionService.EstaEnLinea)
            return;

        _ = Task.Run(EnviarPendientesAsync);
    }


    // =========================================================
    // BORRADOR (venta en captura)
    // =========================================================

    private static string RutaBorrador(int idCaja) =>
        AlmacenLocal.Ruta($"borrador-{idCaja}.json");

    public static void GuardarBorrador(VentaOffline venta) =>
        AlmacenLocal.Guardar(RutaBorrador(venta.IdCaja), venta);

    public static VentaOffline? ObtenerBorrador(int idCaja) =>
        AlmacenLocal.Leer<VentaOffline>(RutaBorrador(idCaja));

    public static void BorrarBorrador(int idCaja) =>
        AlmacenLocal.Borrar(RutaBorrador(idCaja));


    // =========================================================
    // BORRADORES ABANDONADOS EN EL SERVIDOR
    // =========================================================
    //
    // Si se va el internet con una venta del servidor a medias, esa venta
    // se continúa en la caja y el borrador del servidor (que tiene
    // inventario apartado) se cancela en cuanto regresa la conexión.

    private static string RutaAbandonados => AlmacenLocal.Ruta("borradores-abandonados.json");

    public static void RegistrarBorradorAbandonado(int idVenta)
    {
        var ids = ObtenerBorradoresAbandonados();
        if (!ids.Contains(idVenta))
        {
            ids.Add(idVenta);
            AlmacenLocal.Guardar(RutaAbandonados, ids);
        }
    }

    public static List<int> ObtenerBorradoresAbandonados() =>
        AlmacenLocal.Leer<List<int>>(RutaAbandonados) ?? new List<int>();

    private static async Task<bool> CancelarBorradoresAbandonadosAsync()
    {
        var ids = ObtenerBorradoresAbandonados();
        if (ids.Count == 0)
            return true;

        var servicio = new VentasService();

        foreach (var id in ids.ToList())
        {
            var resultado = await servicio.CancelarVentaAsync(id);

            // La sesión venció mientras no había internet: se entra de nuevo.
            if (resultado.CodigoHttp == 401 && await ReautenticarAsync())
                resultado = await servicio.CancelarVentaAsync(id);

            if (!ConexionService.EstaEnLinea)
                return false;

            Console.WriteLine($"Borrador abandonado {id}: {resultado.CodigoHttp} {resultado.Res} {resultado.Msg}");

            // Se olvida solo con respuesta definitiva: cancelado, o ya no
            // existía / ya no era borrador. Con la sesión vencida o una falla
            // del servidor se conserva para el siguiente intento (si no, su
            // inventario se quedaba apartado).
            var definitiva =
                resultado.Res == 1 ||
                resultado.CodigoHttp is >= 200 and < 500 and not 401 and not 408 and not 429;

            if (!definitiva)
                continue;

            // Se vuelve a leer: pudo registrarse otro mientras respondía.
            var actuales = ObtenerBorradoresAbandonados();
            actuales.Remove(id);
            AlmacenLocal.Guardar(RutaAbandonados, actuales);
        }

        return true;
    }


    // =========================================================
    // COLA
    // =========================================================

    /// <summary>
    /// Pasa la venta cobrada a la cola de envío. Primero se escribe la
    /// venta pendiente y después se borra el borrador: si se va la luz
    /// entre los dos pasos, al volver se detecta que ya estaba cobrada.
    /// </summary>
    public static void Encolar(VentaOffline venta)
    {
        venta.Estado = VentaOffline.EstadoPendiente;
        GuardarPendiente(venta);
        BorrarBorrador(venta.IdCaja);
        CambioCola?.Invoke();
        LanzarEnvio();
    }

    public static bool EstaEncolada(string uuid) =>
        CopiaTodas().Any(v => v.Uuid == uuid);


    public static List<VentaOffline> ObtenerPendientes() => CopiaPendientes();


    public static int ContarPorEnviar(int? idTurno = null, int? idCaja = null) =>
        ObtenerPendientes().Count(v =>
            v.Estado == VentaOffline.EstadoPendiente &&
            (idTurno is null || v.IdTurno == idTurno) &&
            (idCaja is null || v.IdCaja == idCaja));


    public static int ContarRechazadas(int? idTurno = null) =>
        ObtenerPendientes().Count(v =>
            v.Estado == VentaOffline.EstadoRechazada &&
            (idTurno is null || v.IdTurno == idTurno));


    /// <summary>Ventas rechazadas por el servidor (con el motivo que mandó).</summary>
    public static List<VentaOffline> ObtenerRechazadas(int? idTurno = null) =>
        ObtenerPendientes()
            .Where(v => v.Estado == VentaOffline.EstadoRechazada &&
                        (idTurno is null || v.IdTurno == idTurno))
            .ToList();


    /// <summary>Ventas cobradas sin conexión de este turno (pendientes o ya enviadas).</summary>
    public static List<VentaOffline> ObtenerDelTurno(int idTurno) =>
        CopiaTodas()
            .Where(v => v.IdTurno == idTurno)
            .OrderBy(v => v.FechaCobro ?? v.FechaCreacion)
            .ToList();


    /// <summary>Ventas a crédito sin conexión de un cliente (por enviar o enviadas).</summary>
    public static List<VentaOffline> ObtenerCreditoLocal(int idCliente) =>
        CopiaTodas()
            .Where(v => v.EsCredito && v.IdCliente == idCliente && v.Estado != VentaOffline.EstadoRechazada && v.Cancelacion is null)
            .ToList();


    /// <summary>
    /// Cancela en la caja una venta sin conexión que todavía no se envía. Espera
    /// a que no se esté enviando nada (para no cancelar una que va en camino).
    /// Regresa el motivo si ya no se puede (ya llegó al servidor, etc.).
    /// </summary>
    public static async Task<string?> CancelarPendienteAsync(string uuid, CancelacionVentaOffline cancelacion)
    {
        if (!await _enviando.WaitAsync(TimeSpan.FromSeconds(40)))
            return "Se están enviando ventas al servidor; intenta de nuevo en unos segundos.";

        try
        {
            var venta = ObtenerPendientes().FirstOrDefault(v => v.Uuid == uuid);

            if (venta is null)
                return "La venta ya llegó al servidor: cancélala con internet desde Cancelaciones.";

            if (venta.Cancelacion is not null)
                return "La venta ya estaba cancelada.";

            if (venta.Estado != VentaOffline.EstadoPendiente)
                return "Esta venta no se puede cancelar en la caja (fue rechazada por el servidor).";

            venta.Cancelacion = cancelacion;
            GuardarPendiente(venta);
        }
        finally
        {
            _enviando.Release();
        }

        CambioCola?.Invoke();
        LanzarEnvio();
        return null;
    }


    /// <summary>Vuelve a poner en cola una venta rechazada (después de corregir el problema).</summary>
    public static void Reintentar(string uuid)
    {
        MarcarParaReintento(ObtenerPendientes().Where(v => v.Uuid == uuid));

        CambioCola?.Invoke();
        LanzarEnvio();
    }


    private static void MarcarParaReintento(IEnumerable<VentaOffline> ventas)
    {
        foreach (var venta in ventas.ToList())
        {
            venta.Estado = VentaOffline.EstadoPendiente;
            venta.UltimoError = string.Empty;
            GuardarPendiente(venta);
        }
    }


    /// <summary>
    /// Vuelve a mandar las ventas y abonos rechazados (de un turno o todos) y
    /// espera a que termine el envío. Regresa cuántos siguen rechazados o sin
    /// enviar de ese turno.
    /// </summary>
    public static async Task<int> ReintentarRechazadosAsync(int? idTurno = null)
    {
        MarcarParaReintento(ObtenerRechazadas(idTurno));
        AbonosPendientesService.MarcarRechazadosParaReintento(idTurno);
        CambioCola?.Invoke();

        if (ConexionService.EstaEnLinea)
        {
            // Si ya hay un envío en curso pudo haber empezado antes de marcar:
            // se espera a que termine y se envía otra vez.
            if (await _enviando.WaitAsync(TimeSpan.FromSeconds(90)))
                _enviando.Release();

            await Task.Run(EnviarPendientesAsync);
        }

        return ContarRechazadas(idTurno) + AbonosPendientesService.ContarRechazados(idTurno)
               + ContarPorEnviar(idTurno) + AbonosPendientesService.ContarPorEnviar(idTurno);
    }


    /// <summary>Texto con las ventas y abonos rechazados (del turno o todos) y el motivo del servidor.</summary>
    public static string DescribirRechazados(int? idTurno = null)
    {
        var lineas = ObtenerRechazadas(idTurno)
            .Select(v => $"• Venta {(string.IsNullOrWhiteSpace(v.FolioTicket) ? v.Folio : v.FolioTicket)}: " +
                         (string.IsNullOrWhiteSpace(v.UltimoError) ? "rechazada por el servidor." : v.UltimoError))
            .Concat(AbonosPendientesService.ObtenerRechazados(idTurno)
                .Select(a => $"• Abono de {a.NombreCliente} (${a.Total:N2}): " +
                             (string.IsNullOrWhiteSpace(a.UltimoError) ? "rechazado por el servidor." : a.UltimoError)));

        return string.Join("\n", lineas);
    }


    // =========================================================
    // ENVÍO AUTOMÁTICO
    // =========================================================

    public static void Iniciar()
    {
        LimpiarEnviadasAntiguas();

        // La cola se lee del disco una vez, fuera de la pantalla.
        _ = Task.Run(() => { lock (_candadoCache) AsegurarCache(); });

        AbonosPendientesService.LimpiarEnviadosAntiguos();
        AbonosPendientesService.CambioCola += () => CambioCola?.Invoke();

        ConexionService.CambioEstado += enLinea =>
        {
            if (enLinea)
                _ = EnviarPendientesAsync();
        };

        // Respaldo por si algo quedó atorado: reintenta cada minuto.
        _temporizador ??= new Timer(
            _ => { if (ConexionService.EstaEnLinea) _ = EnviarPendientesAsync(); },
            null, TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1));

        ConexionService.Iniciar();
    }


    /// <summary>El historial de ventas ya enviadas se conserva 30 días.</summary>
    private static void LimpiarEnviadasAntiguas()
    {
        try
        {
            var limite = DateTime.Now.AddDays(-30);
            foreach (var archivo in Directory.EnumerateFiles(CarpetaEnviadas, "*.json"))
            {
                if (File.GetLastWriteTime(archivo) < limite)
                    File.Delete(archivo);
            }

            // La copia en memoria se vuelve a leer sin las borradas.
            lock (_candadoCache)
            {
                _cachePendientes = null;
                _cacheEnviadas = null;
            }
        }
        catch
        {
            // No es crítico.
        }
    }


    public static async Task EnviarPendientesAsync()
    {
        if (!await _enviando.WaitAsync(0))
            return;

        EstaEnviando = true;
        CambioCola?.Invoke();

        try
        {
            if (!await CancelarBorradoresAbandonadosAsync())
                return;

            var cortado = false;
            var huboEnvios = false;

            foreach (var venta in ObtenerPendientes())
            {
                if (venta.Estado != VentaOffline.EstadoPendiente)
                    continue;

                var resultado = await EnviarAsync(venta);
                huboEnvios |= resultado == ResultadoEnvio.Enviada;

                if (resultado == ResultadoEnvio.SinConexion)
                {
                    cortado = true;
                    break;
                }

                if (resultado == ResultadoEnvio.SesionVencida)
                {
                    UltimoResultado = "Inicia sesión de nuevo para enviar las ventas pendientes.";
                    cortado = true;
                    break;
                }
            }

            // Después de las ventas (un abono puede pagar una venta a crédito
            // hecha sin conexión), los abonos.
            if (!cortado)
            {
                var abonosAntes = AbonosPendientesService.ContarPorEnviar();
                cortado = !await AbonosPendientesService.EnviarPendientesAsync(ReautenticarAsync);
                huboEnvios |= AbonosPendientesService.ContarPorEnviar() < abonosAntes;
            }

            // Al final, los cortes hechos sin conexión (solo cuando ya llegó
            // todo lo de su turno).
            if (!cortado)
                cortado = !await CorteDiferidoService.EnviarPendientesAsync(ReautenticarAsync);

            // Se actualiza la copia de crédito para que refleje lo enviado.
            if (huboEnvios && !cortado)
                await CreditoLocal.DescargarAsync();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error enviando ventas sin conexión: {ex}");
        }
        finally
        {
            EstaEnviando = false;
            _enviando.Release();
            CambioCola?.Invoke();
        }
    }


    private enum ResultadoEnvio { Enviada, Rechazada, ErrorTemporal, SinConexion, SesionVencida }


    private static async Task<ResultadoEnvio> EnviarAsync(VentaOffline venta)
    {
        venta.Intentos++;

        try
        {
            var (status, respuesta) = await PublicarAsync(venta);

            if (status == HttpStatusCode.Unauthorized && await ReautenticarAsync())
                (status, respuesta) = await PublicarAsync(venta);

            if (status == HttpStatusCode.Unauthorized)
                return Guardar(venta, ResultadoEnvio.SesionVencida, "La sesión expiró.");

            if (respuesta?.Res == 1 && respuesta.Data is not null)
            {
                venta.Estado = VentaOffline.EstadoEnviada;
                venta.FechaEnvio = DateTime.Now;
                venta.IdVentaServidor = respuesta.Data.IdVenta;
                venta.FolioTicketServidor = respuesta.Data.FolioTicket;

                ConsecutivoTicketLocal.Aprender(
                    venta.IdCaja,
                    respuesta.Data.CodigoUnidadOperativa,
                    respuesta.Data.SerieTicket,
                    respuesta.Data.NumeroTicket);
                venta.Avisos = respuesta.Data.Avisos.Select(a => a.Msg).ToList();
                venta.UltimoError = string.Empty;

                MoverAEnviadas(venta);

                UltimoResultado = $"Venta {venta.Folio} enviada como {venta.FolioTicketServidor}.";

                if (venta.Avisos.Any(a => !string.IsNullOrWhiteSpace(a)))
                    VentaEnviadaConAvisos?.Invoke(venta);

                return ResultadoEnvio.Enviada;
            }

            var mensaje = respuesta?.Msg ?? $"El servidor respondió {(int)status}.";

            // Rechazo definitivo solo si el servicio respondió con su formato
            // (res = 0) y un 4xx. Un 404 sin respuesta del servicio = todavía
            // no está publicado en el servidor: se queda esperando.
            var definitivo =
                respuesta is not null &&
                (int)status is >= 400 and < 500 and not 404 and not 408 and not 429;

            if (definitivo)
            {
                venta.Estado = VentaOffline.EstadoRechazada;
                var r = Guardar(venta, ResultadoEnvio.Rechazada, mensaje);
                VentaRechazada?.Invoke(venta);
                return r;
            }

            return Guardar(venta, ResultadoEnvio.ErrorTemporal, mensaje);
        }
        catch (Exception ex) when (ConexionService.EsErrorDeRed(ex))
        {
            ConexionService.ReportarFalloDeRed();
            return Guardar(venta, ResultadoEnvio.SinConexion, "Sin conexión.");
        }
        catch (Exception ex)
        {
            return Guardar(venta, ResultadoEnvio.ErrorTemporal, ex.Message);
        }
    }


    private static ResultadoEnvio Guardar(VentaOffline venta, ResultadoEnvio resultado, string error)
    {
        venta.UltimoError = error;
        GuardarPendiente(venta);
        UltimoResultado = error;
        return resultado;
    }


    private static async Task<(HttpStatusCode, RespuestaSincronizar?)> PublicarAsync(VentaOffline venta)
    {
        var cuerpo = new
        {
            uuid = venta.Uuid,
            folio = venta.Folio,
            id_empresa = venta.IdEmpresa,
            id_unidad_operativa = venta.IdUnidadOperativa,
            id_caja = venta.IdCaja,
            id_turno = venta.IdTurno,
            id_usuario = venta.IdUsuario,
            usuario = venta.Usuario,
            tipo_venta = venta.EsCredito ? "CREDITO" : "CONTADO",
            id_cliente = venta.IdCliente,
            tipo_cliente = venta.IdCliente is > 0 ? "FRECUENTE" : "PUBLICO_GENERAL",
            serie_ticket = venta.SerieTicket,
            numero_ticket = venta.NumeroTicket,
            fecha_hora = (venta.FechaCobro ?? venta.FechaCreacion).ToString("yyyy-MM-dd HH:mm:ss"),
            recibido = venta.Recibido,
            cambio = venta.Cambio,
            lineas = venta.Lineas.Select(l => new
            {
                id_producto = l.IdProducto,
                id_presentacion = l.IdPresentacion,
                cantidad_comercial = l.Cantidad,
                factor_conversion = l.FactorConversion,
                // Sin la bandera, el servidor usa el factor del catálogo.
                factor_modificado = l.FactorModificado,
                precio_unitario = l.PrecioUnitario,
                tipo_precio = l.TipoPrecio,
                descripcion_snapshot = $"{l.Nombre} - {l.NombrePresentacion}"
            }),
            pagos = venta.Pagos.Select(p => new
            {
                id_forma_pago = p.IdFormaPago,
                importe = p.Importe,
                referencia = p.Referencia,
                autorizacion = p.Autorizacion,
                id_tpv_bancaria = p.IdTpvBancaria,
                detalle_tarjeta = p.DetalleTarjeta,
                nombre_cliente = p.NombreCliente
            }),
            productos_cancelados = venta.ProductosCancelados.Select(p => new
            {
                id_producto = p.IdProducto,
                id_presentacion = p.IdPresentacion,
                descripcion = string.IsNullOrWhiteSpace(p.Presentacion)
                    ? p.Producto
                    : $"{p.Producto} - {p.Presentacion}",
                cantidad = p.Cantidad,
                precio_unitario = p.PrecioUnitario,
                importe = p.Importe,
                tipo = p.Tipo,
                requirio_autorizacion = p.RequirioAutorizacion,
                id_usuario_autoriza = p.RequirioAutorizacion ? p.IdUsuarioAutoriza : (int?)null,
                usuario_autoriza = p.RequirioAutorizacion ? p.UsuarioAutoriza : null,
                motivo = string.IsNullOrWhiteSpace(p.Motivo) ? null : p.Motivo,
                motivo_detalle = string.IsNullOrWhiteSpace(p.MotivoDetalle) ? null : p.MotivoDetalle,
                fecha_hora = p.Fecha.ToString("yyyy-MM-dd HH:mm:ss")
            }),
            cancelacion = venta.Cancelacion is null
                ? null
                : new
                {
                    motivo = venta.Cancelacion.Motivo,
                    id_usuario_autoriza = venta.Cancelacion.IdUsuarioAutoriza,
                    usuario_autoriza = venta.Cancelacion.UsuarioAutoriza,
                    fecha_hora = venta.Cancelacion.Fecha.ToString("yyyy-MM-dd HH:mm:ss")
                }
        };

        using var cancelacion = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        using var response = await ApiClient.Http.PostAsJsonAsync(
            "api/pos/ventas/sincronizar", cuerpo, cancelacion.Token);

        var contenido = await response.Content.ReadAsStringAsync(cancelacion.Token);
        var inicio = contenido.IndexOf('{');

        RespuestaSincronizar? respuesta = null;
        if (inicio >= 0)
        {
            try
            {
                respuesta = JsonSerializer.Deserialize<RespuestaSincronizar>(
                    contenido[inicio..], AlmacenLocal.Opciones);
            }
            catch (JsonException)
            {
                // Respuesta no JSON: se trata como error temporal del servidor.
            }
        }

        return (response.StatusCode, respuesta);
    }


    /// <summary>
    /// La sesión PHP del servidor caduca. Si la caja tiene en memoria la
    /// contraseña del cajero (de este inicio de sesión), vuelve a entrar.
    /// </summary>
    private static async Task<bool> ReautenticarAsync()
    {
        var (usuario, contrasena) = SesionLocal.CredencialesEnMemoria;
        if (string.IsNullOrEmpty(usuario) || string.IsNullOrEmpty(contrasena))
            return false;

        var login = await new AuthService().LoginAsync(usuario, contrasena);
        return login.Res == 1;
    }


    private sealed class RespuestaSincronizar
    {
        [System.Text.Json.Serialization.JsonPropertyName("res")]
        public int Res { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("msg")]
        public string Msg { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("data")]
        public DatosSincronizar? Data { get; set; }
    }

    private sealed class DatosSincronizar
    {
        [System.Text.Json.Serialization.JsonPropertyName("id_venta")]
        public int IdVenta { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("folio_ticket")]
        public string FolioTicket { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("serie_ticket")]
        public string SerieTicket { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("numero_ticket")]
        public long NumeroTicket { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("codigo_unidad_operativa")]
        public string CodigoUnidadOperativa { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("ya_registrada")]
        public bool YaRegistrada { get; set; }

        [System.Text.Json.Serialization.JsonPropertyName("avisos")]
        public List<AvisoSincronizar> Avisos { get; set; } = new();
    }

    private sealed class AvisoSincronizar
    {
        [System.Text.Json.Serialization.JsonPropertyName("tipo")]
        public string Tipo { get; set; } = string.Empty;

        [System.Text.Json.Serialization.JsonPropertyName("msg")]
        public string Msg { get; set; } = string.Empty;
    }
}
