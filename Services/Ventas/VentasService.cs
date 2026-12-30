using System;
using System.Collections.Generic;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Api;
using NovaCoreESDM.Services.Offline;

namespace NovaCoreESDM.Services.Ventas;

public class VentasService
{
    // Agregar, quitar o cambiar productos debe responder rápido. Si el
    // servidor no contesta en este tiempo se toma como "sin internet" y
    // la venta sigue en la caja, en vez de quedarse trabada 30 segundos.
    // (Pagos y finalizar conservan el tiempo normal.)
    private static readonly TimeSpan TiempoMaximoRapido = TimeSpan.FromSeconds(8);

    private static System.Threading.CancellationToken LimiteRapido() =>
        new System.Threading.CancellationTokenSource(TiempoMaximoRapido).Token;


    // =========================================================
    // CONFIGURACIÓN JSON
    // =========================================================

    private static readonly JsonSerializerOptions JsonOptions =
        new()
        {
            PropertyNameCaseInsensitive = true,

            // PostgreSQL/PHP puede devolver algunos numeric
            // como string. Esto permite leer ambos casos.
            NumberHandling =
                JsonNumberHandling.AllowReadingFromString
        };


    // =========================================================
    // OBTENER VENTA ACTUAL DEL TURNO
    // =========================================================

    /// <param name="idVenta">
    /// Una venta en particular del turno (ticket enviado que se está
    /// cobrando aparte): GET ventas/{id}, misma forma que ventas/actual.
    /// </param>
    public async Task<VentaActualResponse>
        ObtenerVentaActualAsync(
            int idTurno,
            int? idVenta = null)
    {
        try
        {
            var endpoint =
                idVenta is > 0
                    ? $"api/pos/ventas/{idVenta}?id_turno={idTurno}"
                    : $"api/pos/ventas/actual?id_turno={idTurno}";


            var response =
                await ApiClient.Http.GetAsync(
                    endpoint,
                    LimiteRapido());


            var contenido =
                await response.Content
                    .ReadAsStringAsync();


            // =================================================
            // DEBUG
            // =================================================

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "RESPUESTA API VENTA ACTUAL:");

            Console.WriteLine(
                $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

            Console.WriteLine(
                contenido);

            Console.WriteLine(
                "====================================");


            // =================================================
            // LIMPIAR POSIBLES NOTICES PHP
            // =================================================

            contenido =
                LimpiarRespuestaPhp(
                    contenido);


            if (string.IsNullOrWhiteSpace(
                contenido))
            {
                return new VentaActualResponse
                {
                    Res = 0,

                    Msg =
                        "El servidor no devolvió información de la venta actual."
                };
            }


            // =================================================
            // DESERIALIZAR
            // =================================================

            var resultado =
                JsonSerializer
                    .Deserialize<VentaActualResponse>(
                        contenido,
                        JsonOptions);


            return resultado ??
                   new VentaActualResponse
                   {
                       Res = 0,

                       Msg =
                           "El servidor devolvió una respuesta inválida."
                   };
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR JSON VENTA ACTUAL:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new VentaActualResponse
            {
                Res = 0,

                Msg =
                    $"La respuesta de la venta actual no tiene un formato válido: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR AL CONSULTAR VENTA ACTUAL:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new VentaActualResponse
            {
                Res = 0,

                Msg =
                    $"No fue posible consultar la venta actual: {ex.Message}"
            };
        }
    }


    // =========================================================
    // CREAR VENTA
    // =========================================================

    public async Task<CrearVentaResponse>
        CrearVentaAsync(
            CrearVentaRequest request)
    {
        try
        {
            var response =
                await ApiClient.Http.PostAsJsonAsync(
                    "api/pos/ventas",
                    request,
                    LimiteRapido());


            var contenido =
                await response.Content
                    .ReadAsStringAsync();


            // =================================================
            // DEBUG
            // =================================================

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "RESPUESTA API CREAR VENTA:");

            Console.WriteLine(
                $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

            Console.WriteLine(
                contenido);

            Console.WriteLine(
                "====================================");


            // =================================================
            // LIMPIAR POSIBLES NOTICES PHP
            // =================================================

            contenido =
                LimpiarRespuestaPhp(
                    contenido);


            if (string.IsNullOrWhiteSpace(
                contenido))
            {
                return new CrearVentaResponse
                {
                    Res = 0,

                    Msg =
                        "El servidor no devolvió información al crear la venta."
                };
            }


            // =================================================
            // DESERIALIZAR
            // =================================================

            var resultado =
                JsonSerializer
                    .Deserialize<CrearVentaResponse>(
                        contenido,
                        JsonOptions);


            return resultado ??
                   new CrearVentaResponse
                   {
                       Res = 0,

                       Msg =
                           "El servidor devolvió una respuesta inválida."
                   };
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR JSON AL CREAR VENTA:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new CrearVentaResponse
            {
                Res = 0,

                Msg =
                    $"La respuesta al crear la venta no tiene un formato válido: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR AL CREAR VENTA:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new CrearVentaResponse
            {
                Res = 0,

                Msg =
                    $"No fue posible crear la venta: {ex.Message}"
            };
        }
    }
    
    
    
    // =========================================================
// ACTUALIZAR DATOS GENERALES DE LA VENTA
// =========================================================

public async Task<ActualizarVentaResponse>
    ActualizarVentaAsync(
        int idVenta,
        ActualizarVentaRequest request)
{
    try
    {
        var response =
            await ApiClient.Http
                .PutAsJsonAsync(
                    $"api/pos/ventas/{idVenta}",
                    request
                );


        var contenido =
            await response.Content
                .ReadAsStringAsync();


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "RESPUESTA API ACTUALIZAR VENTA:");

        Console.WriteLine(
            $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

        Console.WriteLine(
            contenido);

        Console.WriteLine(
            "====================================");


        contenido =
            LimpiarRespuestaPhp(
                contenido
            );


        if (string.IsNullOrWhiteSpace(
                contenido))
        {
            return new ActualizarVentaResponse
            {
                Res = 0,
                Msg =
                    "El servidor no devolvió información al actualizar la venta."
            };
        }


        var resultado =
            JsonSerializer
                .Deserialize<ActualizarVentaResponse>(
                    contenido,
                    JsonOptions
                );


        return resultado
               ?? new ActualizarVentaResponse
               {
                   Res = 0,
                   Msg =
                       "El servidor devolvió una respuesta inválida al actualizar la venta."
               };
    }
    catch (JsonException ex)
    {
        return new ActualizarVentaResponse
        {
            Res = 0,
            Msg =
                $"La respuesta al actualizar la venta no tiene un formato válido: {ex.Message}"
        };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

        return new ActualizarVentaResponse
        {
            Res = 0,
            Msg =
                $"No fue posible actualizar la venta: {ex.Message}"
        };
    }
}




    // =========================================================
    // AGREGAR PRODUCTO A LA VENTA
    // =========================================================

    public async Task<AgregarProductoVentaResponse>
        AgregarProductoAsync(
            int idVenta,
            AgregarProductoVentaRequest request)
    {
        try
        {
            var response =
                await ApiClient.Http.PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/productos",
                    request,
                    LimiteRapido());


            var contenido =
                await response.Content
                    .ReadAsStringAsync();


            // =================================================
            // DEBUG
            // =================================================

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "RESPUESTA API AGREGAR PRODUCTO:");

            Console.WriteLine(
                $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

            Console.WriteLine(
                contenido);

            Console.WriteLine(
                "====================================");


            // =================================================
            // LIMPIAR POSIBLES NOTICES PHP
            // =================================================

            contenido =
                LimpiarRespuestaPhp(
                    contenido);


            if (string.IsNullOrWhiteSpace(
                contenido))
            {
                return new AgregarProductoVentaResponse
                {
                    Res = 0,

                    Msg =
                        "El servidor no devolvió información al agregar el producto."
                };
            }


            // =================================================
            // DESERIALIZAR
            // =================================================

            var resultado =
                JsonSerializer
                    .Deserialize<AgregarProductoVentaResponse>(
                        contenido,
                        JsonOptions);


            return resultado ??
                   new AgregarProductoVentaResponse
                   {
                       Res = 0,

                       Msg =
                           "El servidor devolvió una respuesta inválida."
                   };
        }
        catch (JsonException ex)
        {
            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR JSON AL AGREGAR PRODUCTO:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new AgregarProductoVentaResponse
            {
                Res = 0,

                Msg =
                    $"La respuesta al agregar el producto no tiene un formato válido: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "ERROR AL AGREGAR PRODUCTO:");

            Console.WriteLine(ex);

            Console.WriteLine(
                "====================================");


            return new AgregarProductoVentaResponse
            {
                Res = 0,

                Msg =
                    $"No fue posible agregar el producto: {ex.Message}"
            };
        }
    }
    
    
    // =========================================================
    // PROMOCIONES CONFIGURABLES (CHG-0005 fase 2)
    // =========================================================

    public async Task<PromocionesVentaResponse> ObtenerPromocionesVentaAsync(int idVenta)
    {
        try
        {
            using var response =
                await ApiClient.Http.GetAsync(
                    $"api/pos/ventas/{idVenta}/promociones",
                    LimiteRapido());

            if (!response.IsSuccessStatusCode)
                return new PromocionesVentaResponse { Res = 0 };

            var contenido =
                LimpiarRespuestaPhp(
                    await response.Content.ReadAsStringAsync());

            return string.IsNullOrWhiteSpace(contenido)
                ? new PromocionesVentaResponse { Res = 0 }
                : JsonSerializer.Deserialize<PromocionesVentaResponse>(contenido, JsonOptions)
                  ?? new PromocionesVentaResponse { Res = 0 };
        }
        catch (Exception)
        {
            // No es crítico: sin respuesta simplemente no se ofrecen promociones.
            return new PromocionesVentaResponse { Res = 0 };
        }
    }


    // =========================================================
    // PAGOS DEL TICKET: VER Y QUITAR UNO (SQL 254)
    // =========================================================

    public async Task<PagosVentaResponse> ObtenerPagosVentaAsync(int idVenta)
    {
        try
        {
            using var response =
                await ApiClient.Http.GetAsync(
                    $"api/pos/ventas/{idVenta}/pagos",
                    LimiteRapido());

            return await LeerPagosVentaAsync(response);
        }
        catch (Exception ex)
        {
            return new PagosVentaResponse { Res = 0, Msg = $"No fue posible consultar los pagos: {ex.Message}" };
        }
    }


    /// <summary>
    /// Quita un pago registrado por error (queda CANCELADO en el servidor).
    /// Solo la cajera del turno, antes de terminar la venta.
    /// </summary>
    public async Task<PagosVentaResponse> CancelarPagoVentaAsync(int idVenta, int idPago, string motivo)
    {
        try
        {
            using var response =
                await ApiClient.Http.PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/pagos/{idPago}/cancelar",
                    new CancelarPagoRequest { Motivo = motivo });

            return await LeerPagosVentaAsync(response);
        }
        catch (Exception ex)
        {
            return new PagosVentaResponse { Res = 0, Msg = $"No fue posible quitar el pago: {ex.Message}" };
        }
    }


    private static async Task<PagosVentaResponse> LeerPagosVentaAsync(System.Net.Http.HttpResponseMessage response)
    {
        var contenido =
            LimpiarRespuestaPhp(
                await response.Content.ReadAsStringAsync());

        if (string.IsNullOrWhiteSpace(contenido))
            return new PagosVentaResponse { Res = 0, Msg = $"El servidor no respondió ({(int)response.StatusCode})." };

        try
        {
            return JsonSerializer.Deserialize<PagosVentaResponse>(contenido, JsonOptions)
                   ?? new PagosVentaResponse { Res = 0, Msg = "Respuesta vacía del servidor." };
        }
        catch (JsonException)
        {
            // Servidor sin la ruta todavía (SQL 254 sin aplicar) u otra respuesta no JSON.
            return new PagosVentaResponse
            {
                Res = 0,
                Msg = (int)response.StatusCode == 404
                    ? "Este servidor todavía no permite quitar pagos."
                    : $"Respuesta no válida del servidor ({(int)response.StatusCode})."
            };
        }
    }


    public async Task<AplicarPromocionResponse> AplicarPromocionAsync(int idVenta, int idPromocion)
    {
        try
        {
            using var response =
                await ApiClient.Http.PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/promociones/{idPromocion}/aplicar",
                    new { },
                    LimiteRapido());

            var contenido =
                LimpiarRespuestaPhp(
                    await response.Content.ReadAsStringAsync());

            Console.WriteLine($"RESPUESTA API APLICAR PROMOCION ({(int)response.StatusCode}): {contenido}");

            return string.IsNullOrWhiteSpace(contenido)
                ? new AplicarPromocionResponse { Res = 0, Msg = "El servidor no devolvió información al aplicar la promoción." }
                : JsonSerializer.Deserialize<AplicarPromocionResponse>(contenido, JsonOptions)
                  ?? new AplicarPromocionResponse { Res = 0, Msg = "El servidor devolvió una respuesta inválida." };
        }
        catch (JsonException)
        {
            return new AplicarPromocionResponse { Res = 0, Msg = "El servidor todavía no tiene las promociones configurables." };
        }
    }


    // =========================================================
    // PRODUCTO GRATIS POR PROMOCIÓN (CHG-0005)
    // =========================================================
    //
    // POST /api/pos/ventas/{id}/productos/{detalle}/promocion
    // { "cantidad": N }  → N piezas pasan a una línea aparte a $0.00
    // (PROMOCION). Necesita la autorización abierta de un administrador
    // (o que el usuario del POS sea administrador); si no, 403.
    // =========================================================

    public async Task<RespuestaProductoGratis> RegistrarProductoGratisAsync(
        int idVenta,
        int idDetalle,
        decimal cantidad)
    {
        try
        {
            var response =
                await ApiClient.Http.PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/productos/{idDetalle}/promocion",
                    new { cantidad },
                    LimiteRapido());

            var contenido =
                LimpiarRespuestaPhp(
                    await response.Content.ReadAsStringAsync());

            Console.WriteLine($"RESPUESTA API PRODUCTO GRATIS ({(int)response.StatusCode}): {contenido}");

            if (string.IsNullOrWhiteSpace(contenido))
            {
                return new RespuestaProductoGratis
                {
                    Res = 0,
                    Msg = (int)response.StatusCode == 404
                        ? "El servidor todavía no tiene «Producto gratis». Hay que publicar el backend."
                        : "El servidor no devolvió información al regalar el producto."
                };
            }

            return JsonSerializer.Deserialize<RespuestaProductoGratis>(contenido, JsonOptions)
                   ?? new RespuestaProductoGratis { Res = 0, Msg = "El servidor devolvió una respuesta inválida." };
        }
        catch (JsonException)
        {
            return new RespuestaProductoGratis
            {
                Res = 0,
                Msg = "El servidor todavía no tiene «Producto gratis» o respondió con un formato desconocido."
            };
        }
    }


    // =========================================================
    // ELIMINAR PRODUCTO DEL CARRITO
    // =========================================================

    /// <summary>
    /// ?autorizado=1 (CHG-0002) y el motivo que dio el cajero (SQL 233).
    /// Un servidor sin SQL 233 ignora el motivo.
    /// </summary>
    private static string QueryEliminarProducto(bool autorizado, string? motivo, string? motivoDetalle)
    {
        var partes = new List<string>();

        if (autorizado)
            partes.Add("autorizado=1");

        if (!string.IsNullOrWhiteSpace(motivo))
            partes.Add("motivo=" + Uri.EscapeDataString(motivo.Trim()));

        if (!string.IsNullOrWhiteSpace(motivoDetalle))
            partes.Add("motivo_detalle=" + Uri.EscapeDataString(motivoDetalle.Trim()));

        return partes.Count == 0 ? string.Empty : "?" + string.Join("&", partes);
    }
    
    public async Task<EliminarProductoVentaResponse>
        EliminarProductoAsync(
            int idVenta,
            int idDetalle,
            bool autorizado = false,
            string? motivo = null,
            string? motivoDetalle = null)
    {
        try
        {
            // autorizado=1: un administrador lo autorizó (CHG-0002); el
            // servidor lo valida con la autorización abierta.
            var response =
                await ApiClient.Http.DeleteAsync(
                    $"api/pos/ventas/{idVenta}/productos/{idDetalle}" +
                    QueryEliminarProducto(autorizado, motivo, motivoDetalle),
                    LimiteRapido()
                );

            var contenido =
                await response.Content.ReadAsStringAsync();

            Console.WriteLine(
                "====================================");

            Console.WriteLine(
                "RESPUESTA API ELIMINAR PRODUCTO:");

            Console.WriteLine(
                $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

            Console.WriteLine(
                contenido);

            Console.WriteLine(
                "====================================");


            contenido =
                LimpiarRespuestaPhp(
                    contenido);


            var resultado =
                JsonSerializer.Deserialize<EliminarProductoVentaResponse>(
                    contenido,
                    JsonOptions);


            return resultado ??
                   new EliminarProductoVentaResponse
                   {
                       Res = 0,
                       Msg =
                           "El servidor devolvió una respuesta inválida."
                   };
        }
        catch (Exception ex)
        {
            if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

            return new EliminarProductoVentaResponse
            {
                Res = 0,
                Msg =
                    $"No fue posible eliminar el producto: {ex.Message}"
            };
        }
    }
    
    
// =========================================================
// ACTUALIZAR DETALLE DE PRODUCTO
// =========================================================
//
// Este método es el principal.
//
// Permite actualizar:
//
// - Cantidad
// - Precio automático
// - Tipo de precio manual
// - Regresar a automático
//
// El backend es quien resuelve siempre el precio final.
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    ActualizarDetalleProductoAsync(
        int idVenta,
        int idDetalle,
        ActualizarCantidadVentaRequest request) =>
    await ActualizarDetalleAsync(
        idVenta,
        idDetalle,
        request);


// =========================================================
// CAMBIAR LA PRESENTACIÓN DE UN RENGLÓN
// =========================================================
//
// PUT con solo id_presentacion: el servidor mantiene el renglón,
// la cantidad comercial y el tipo de precio (si la presentación
// nueva no lo tiene, pasa a MENUDEO), mueve lo apartado y no pide
// autorización. Va aparte de ActualizarCantidadVentaRequest para no
// mandar tipo_precio_maximo = null (eso quita un precio manual).
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    CambiarPresentacionAsync(
        int idVenta,
        int idDetalle,
        int idPresentacion,
        decimal? cantidadComercial = null) =>
    await ActualizarDetalleAsync(
        idVenta,
        idDetalle,
        new CambiarPresentacionVentaRequest
        {
            IdPresentacion = idPresentacion,
            CantidadComercial = cantidadComercial
        });


// =========================================================
// CAMBIAR CUÁNTO CONTIENE EL RENGLÓN (solo esta venta)
// =========================================================
//
// PUT con solo factor_conversion: el servidor ajusta el precio en
// proporción, vuelve a apartar y deja registro (sin contraseña).
// 422 en la presentación base o valor inválido; 409 en promoción.
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    CambiarContenidoAsync(
        int idVenta,
        int idDetalle,
        decimal factorConversion) =>
    await ActualizarDetalleAsync(
        idVenta,
        idDetalle,
        new CambiarContenidoVentaRequest
        {
            FactorConversion = factorConversion
        });


private async Task<ActualizarCantidadVentaResponse>
    ActualizarDetalleAsync<TRequest>(
        int idVenta,
        int idDetalle,
        TRequest request)
{
    try
    {
        var response =
            await ApiClient.Http.PutAsJsonAsync(
                $"api/pos/ventas/{idVenta}/productos/{idDetalle}",
                request,
                LimiteRapido());

        var contenido =
            await response.Content
                .ReadAsStringAsync();


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "RESPUESTA API ACTUALIZAR DETALLE:");

        Console.WriteLine(
            $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

        Console.WriteLine(
            contenido);

        Console.WriteLine(
            "====================================");


        contenido =
            LimpiarRespuestaPhp(
                contenido);


        if (string.IsNullOrWhiteSpace(
                contenido))
        {
            return new ActualizarCantidadVentaResponse
            {
                Res = 0,
                Msg =
                    "El servidor no devolvió información al actualizar el producto."
            };
        }


        var resultado =
            JsonSerializer.Deserialize<ActualizarCantidadVentaResponse>(
                contenido,
                JsonOptions);


        return resultado ??
               new ActualizarCantidadVentaResponse
               {
                   Res = 0,
                   Msg =
                       "El servidor devolvió una respuesta inválida."
               };
    }
    catch (JsonException ex)
    {
        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "ERROR JSON AL ACTUALIZAR DETALLE:");

        Console.WriteLine(ex);

        Console.WriteLine(
            "====================================");


        return new ActualizarCantidadVentaResponse
        {
            Res = 0,
            Msg =
                $"La respuesta al actualizar el producto no tiene un formato válido: {ex.Message}"
        };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "ERROR AL ACTUALIZAR DETALLE:");

        Console.WriteLine(ex);

        Console.WriteLine(
            "====================================");


        return new ActualizarCantidadVentaResponse
        {
            Res = 0,
            Msg =
                $"No fue posible actualizar el producto: {ex.Message}"
        };
    }
}


// =========================================================
// ACTUALIZAR ÚNICAMENTE CANTIDAD
// =========================================================
//
// Conservamos este método para no romper el código actual
// del ViewModel.
//
// Internamente utiliza el método nuevo.
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    ActualizarCantidadProductoAsync(
        int idVenta,
        int idDetalle,
        decimal cantidadComercial,
        bool autorizado = false,
        string? motivo = null,
        string? motivoDetalle = null)
{
    var request =
        new ActualizarCantidadVentaRequest
        {
            CantidadComercial =
                cantidadComercial,

            Autorizado =
                autorizado ? true : null,

            // SQL 233: por qué se quitó (solo productos anteriores).
            Motivo =
                string.IsNullOrWhiteSpace(motivo) ? null : motivo,

            MotivoDetalle =
                string.IsNullOrWhiteSpace(motivoDetalle) ? null : motivoDetalle,

            /*
             * No mandamos PrecioAutomatico.
             *
             * Al ir como null, el backend conserva la
             * configuración actual de precio de la línea.
             *
             * Ejemplo:
             *
             * Si la línea está en automático:
             *     seguirá automática.
             *
             * Si está forzada a MAYOREO:
             *     seguirá forzada a MAYOREO.
             */
            PrecioAutomatico = null
        };


    return await ActualizarDetalleProductoAsync(
        idVenta,
        idDetalle,
        request);
}


// =========================================================
// ESTABLECER PRECIO MANUAL
// =========================================================
//
// El backend actual recibe directamente:
//
// tipo_precio = "MAYOREO"
// tipo_precio = "BODEGAS"
// tipo_precio = "DISTRIBUIDOR"
// etc.
//
// El backend valida que el tipo exista como precio vigente
// para la presentación y resuelve:
//
// - precio_unitario
// - precio_automatico
// - tipo_precio_maximo
// - tipo_precio_aplicado
// - id_precio_aplicado
//
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    EstablecerPrecioManualAsync(
        int idVenta,
        int idDetalle,
        string tipoPrecio,
        decimal? precioPersonalizado = null,
        bool crearPrecioUnidad = false,
        bool? predeterminado = null)
{
    if (string.IsNullOrWhiteSpace(
            tipoPrecio))
    {
        return new ActualizarCantidadVentaResponse
        {
            Res = 0,
            Msg =
                "Debe seleccionar un tipo de precio."
        };
    }


   var request =
        new ActualizarCantidadVentaRequest
        {
            TipoPrecio = tipoPrecio.Trim(),
            PrecioUnitario = precioPersonalizado,
            CrearPrecioUnidad = crearPrecioUnidad ? true : null,
            Predeterminado = predeterminado
        };


    return await ActualizarDetalleProductoAsync(
        idVenta,
        idDetalle,
        request);
}


// =========================================================
// REGRESAR A PRECIO AUTOMÁTICO
// =========================================================
//
// MUY IMPORTANTE:
//
// Aquí necesitamos mandar:
//
// precio_automatico = true
// tipo_precio_maximo = null
//
// Ese null debe viajar en el JSON para quitar cualquier
// precio manual o límite previamente guardado.
// =========================================================

public async Task<ActualizarCantidadVentaResponse>
    EstablecerPrecioAutomaticoAsync(
        int idVenta,
        int idDetalle)
{
    var request =
        new ActualizarCantidadVentaRequest
        {
            PrecioAutomatico = true,
            TipoPrecioMaximo = null
        };


    return await ActualizarDetalleProductoAsync(
        idVenta,
        idDetalle,
        request);
}


// =========================================================
// CANCELAR CARRITO COMPLETO
// =========================================================

public async Task<CancelarVentaResponse>
    CancelarVentaAsync(
        int idVenta)
{
    // Con página de error o respuesta vacía también se dice qué contestó el
    // servidor (sesión vencida, ya no existe...). Un 200 ilegible NO cuenta:
    // no es una respuesta del punto de venta.
    var codigoError = 0;

    try
    {
        var response =
            await ApiClient.Http.PostAsJsonAsync(
                $"api/pos/ventas/{idVenta}/cancelar",
                new
                {
                    motivo =
                        "Carrito cancelado por el cajero"
                });

        if ((int)response.StatusCode >= 400)
            codigoError = (int)response.StatusCode;

        var contenido =
            await response.Content
                .ReadAsStringAsync();


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "RESPUESTA API CANCELAR VENTA:");

        Console.WriteLine(
            $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

        Console.WriteLine(
            contenido);

        Console.WriteLine(
            "====================================");


        contenido =
            LimpiarRespuestaPhp(
                contenido);


        if (string.IsNullOrWhiteSpace(contenido))
        {
            return new CancelarVentaResponse
            {
                Res = 0,
                CodigoHttp = codigoError,
                Msg =
                    "El servidor no devolvió información al cancelar el carrito."
            };
        }


        var resultado =
            JsonSerializer.Deserialize<CancelarVentaResponse>(
                contenido,
                JsonOptions);

        if (resultado is not null)
            resultado.CodigoHttp = (int)response.StatusCode;


        return resultado ??
               new CancelarVentaResponse
               {
                   Res = 0,
                   Msg =
                       "El servidor devolvió una respuesta inválida."
               };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

        return new CancelarVentaResponse
        {
            Res = 0,
            CodigoHttp = codigoError,
            Msg =
                $"No fue posible cancelar el carrito: {ex.Message}"
        };
    }
}



// =========================================================
// REGUSTRAR VENTA
// =========================================================


public async Task<RegistrarPagoResponse>
    RegistrarPagoAsync(
        int idVenta,
        RegistrarPagoRequest request)
{
    try
    {
        var response =
            await ApiClient.Http
                .PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/pagos",
                    request);

        var contenido =
            await response.Content
                .ReadAsStringAsync();


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "RESPUESTA API REGISTRAR PAGO:");

        Console.WriteLine(
            $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

        Console.WriteLine(
            contenido);

        Console.WriteLine(
            "====================================");


        contenido =
            LimpiarRespuestaPhp(
                contenido);


        if (string.IsNullOrWhiteSpace(contenido))
        {
            return new RegistrarPagoResponse
            {
                Res = 0,
                Msg =
                    "El servidor no devolvió información al registrar el pago."
            };
        }


        var resultado =
            JsonSerializer.Deserialize<RegistrarPagoResponse>(
                contenido,
                JsonOptions);


        return resultado ??
               new RegistrarPagoResponse
               {
                   Res = 0,
                   Msg =
                       "El servidor devolvió una respuesta inválida."
               };
    }
    catch (JsonException ex)
    {
        return new RegistrarPagoResponse
        {
            Res = 0,
            Msg =
                $"La respuesta del pago no tiene un formato válido: {ex.Message}"
        };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

        return new RegistrarPagoResponse
        {
            Res = 0,
            Msg =
                $"No fue posible registrar el pago: {ex.Message}"
        };
    }
}


// =========================================================
// PAGO CON SALDO DEL CLIENTE (monedero)
// =========================================================
//
// Ruta propia: el servidor pone la forma de pago «Saldo», valida que
// le alcance y lo descuenta en la misma transacción que el pago.
// =========================================================

public async Task<RegistrarPagoResponse> RegistrarPagoSaldoAsync(
    int idVenta,
    NovaCoreESDM.Models.Ventas.PagoSaldoRequest request)
{
    try
    {
        var response = await ApiClient.Http.PostAsJsonAsync($"api/pos/ventas/{idVenta}/pagos/saldo", request);
        var contenido = await response.Content.ReadAsStringAsync();

        Console.WriteLine($"RESPUESTA API PAGO CON SALDO ({(int)response.StatusCode}): {contenido}");

        contenido = LimpiarRespuestaPhp(contenido);

        if (string.IsNullOrWhiteSpace(contenido))
            return new RegistrarPagoResponse
            {
                Res = 0,
                Msg = (int)response.StatusCode == 404
                    ? "El servidor todavía no acepta pagos con saldo."
                    : "El servidor no devolvió información al registrar el pago con saldo."
            };

        return JsonSerializer.Deserialize<RegistrarPagoResponse>(contenido, JsonOptions)
               ?? new RegistrarPagoResponse { Res = 0, Msg = "El servidor devolvió una respuesta inválida." };
    }
    catch (JsonException ex)
    {
        return new RegistrarPagoResponse { Res = 0, Msg = $"La respuesta del pago no tiene un formato válido: {ex.Message}" };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();
        return new RegistrarPagoResponse { Res = 0, Msg = $"No fue posible registrar el pago con saldo: {ex.Message}" };
    }
}


// =========================================================
// FINALIZAR VENTA
// =========================================================



public async Task<FinalizarVentaResponse>
    FinalizarVentaAsync(
        int idVenta)
{
    try
    {
        var response =
            await ApiClient.Http
                .PostAsJsonAsync(
                    $"api/pos/ventas/{idVenta}/finalizar",
                    new { }
                );

        var contenido =
            await response.Content
                .ReadAsStringAsync();


        Console.WriteLine(
            "====================================");

        Console.WriteLine(
            "RESPUESTA API FINALIZAR VENTA:");

        Console.WriteLine(
            $"HTTP STATUS: {(int)response.StatusCode} {response.StatusCode}");

        Console.WriteLine(
            contenido);

        Console.WriteLine(
            "====================================");


        contenido =
            LimpiarRespuestaPhp(
                contenido
            );


        if (string.IsNullOrWhiteSpace(contenido))
        {
            return new FinalizarVentaResponse
            {
                Res = 0,
                Msg =
                    "El servidor no devolvió información al finalizar la venta."
            };
        }


        var resultado =
            JsonSerializer.Deserialize<FinalizarVentaResponse>(
                contenido,
                JsonOptions
            );


        return resultado ??
               new FinalizarVentaResponse
               {
                   Res = 0,
                   Msg =
                       "El servidor devolvió una respuesta inválida al finalizar la venta."
               };
    }
    catch (JsonException ex)
    {
        return new FinalizarVentaResponse
        {
            Res = 0,
            Msg =
                $"La respuesta al finalizar la venta no tiene un formato válido: {ex.Message}"
        };
    }
    catch (Exception ex)
    {
        if (ConexionService.EsErrorDeRed(ex)) ConexionService.ReportarFalloDeRed();

        return new FinalizarVentaResponse
        {
            Res = 0,
            Msg =
                $"No fue posible finalizar la venta: {ex.Message}"
        };
    }
}


    // =========================================================
    // LIMPIAR RESPUESTA PHP
    // =========================================================

    private static string LimpiarRespuestaPhp(
        string contenido)
    {
        if (string.IsNullOrWhiteSpace(
            contenido))
        {
            return contenido;
        }


        var inicioJson =
            contenido.IndexOf('{');


        return inicioJson >= 0
            ? contenido.Substring(
                inicioJson)
            : contenido;
    }
}


/// <summary>Respuesta de api/pos/ventas/{id}/productos/{detalle}/promocion (CHG-0005).</summary>
public class RespuestaProductoGratis
{
    [System.Text.Json.Serialization.JsonPropertyName("res")]
    public int Res { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("msg")]
    public string? Msg { get; set; }

    [System.Text.Json.Serialization.JsonPropertyName("codigo")]
    public string? Codigo { get; set; }
}
