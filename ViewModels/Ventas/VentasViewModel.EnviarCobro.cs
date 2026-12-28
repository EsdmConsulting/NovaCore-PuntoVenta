using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Tickets;
using NovaCoreESDM.Services.CobroTickets;
using NovaCoreESDM.Services.Offline;
using NovaCoreESDM.Services.Printing;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Caja que solo vende: en lugar de COBRAR envía el ticket a otra caja de la
/// sucursal (normal, con turno abierto) e imprime el pase del cliente.
/// Caja que cobra: abre el ticket enviado (escaneando el pase o desde
/// «Cobro de tickets») y lo cobra como una venta normal.
/// </summary>
public partial class VentasViewModel
{
    private readonly CobroTicketsService _cobroTicketsService = new();

    /// <summary>La vista muestra la lista y regresa la caja elegida (null = canceló).</summary>
    /// <summary>La vista muestra la ventana de envío: caja y datos del pedido (null = canceló).</summary>
    public Func<IReadOnlyList<CajaCobro>, Task<(CajaCobro Caja, DatosPedidoEnvio Datos)?>>? SolicitarCajaDestino { get; set; }

    public bool EsCajaSoloVende => PosSession.CajaSoloVende;

    public bool EsCajaQueCobra => !PosSession.CajaSoloVende;

    private bool _enviandoACobro;


    /// <summary>
    /// Esta instancia cobra un ticket enviado aparte (no es la venta del
    /// carrito): carga solo esa venta y nunca la venta sin conexión.
    /// </summary>
    public int IdVentaACobrar { get; private set; }


    /// <summary>
    /// «Cobro de tickets»: toma el ticket para cobrarlo aparte (aunque la
    /// caja tenga otra venta en curso) y lo carga en esta instancia.
    /// </summary>
    public async Task<bool> TomarTicketParaCobroAparteAsync(int idVenta, string? codigoPase, EnvioVenta? envio = null)
    {
        MensajeError = string.Empty;

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para cobrar tickets.";
            return false;
        }

        if (!ConexionService.EstaEnLinea)
        {
            MensajeError = "Para cobrar un ticket de otra caja se necesita internet.";
            return false;
        }

        var tomada = await _cobroTicketsService.TomarAsync(idVenta, codigoPase, aparte: true);

        if (!tomada.Ok)
        {
            MensajeError = tomada.Msg ?? "No fue posible abrir el ticket.";
            return false;
        }

        IdVentaACobrar = tomada.Data?.IdVenta > 0 ? tomada.Data.IdVenta : idVenta;

        // Datos del pedido de la lista (si el servidor manda "envio" se reemplazan).
        AsignarEnvio(IdVentaACobrar, envio);

        await CargarVentaActualAsync();

        if (IdVentaActual != IdVentaACobrar)
        {
            await SoltarTicketAparteAsync();
            MensajeError = string.IsNullOrWhiteSpace(MensajeError)
                ? "No fue posible cargar el ticket para cobrarlo."
                : MensajeError;
            return false;
        }

        return true;
    }


    /// <summary>
    /// Terminó la ventana de cobro. Si no se pagó, el ticket regresa a la
    /// lista (pendiente en esta caja). true = quedó cobrado.
    /// </summary>
    public async Task<bool> SoltarTicketAparteAsync()
    {
        var id = IdVentaACobrar;
        var cobrado = IdVentaActual == 0 && Carrito.Count == 0;

        try
        {
            if (!cobrado && id > 0)
            {
                var devuelto = await _cobroTicketsService.DevolverAsync(id);

                if (!devuelto.Ok)
                    MensajeError = devuelto.Msg ?? "No fue posible regresar el ticket a la lista.";
            }
        }
        finally
        {
            IdVentaACobrar = 0;
            LimpiarVentaEnviada();
            CobroEnCurso = false;
        }

        return cobrado;
    }


    // Evento estático: se guarda para quitarlo en Liberar().
    private Action? _alCambiarModoCaja;

    private void IniciarModoCaja()
    {
        _alCambiarModoCaja = () =>
            Dispatcher.UIThread.Post(() =>
            {
                OnPropertyChanged(nameof(EsCajaSoloVende));
                OnPropertyChanged(nameof(EsCajaQueCobra));
                OnPropertyChanged(nameof(TeclaPedidoAnticipado));
            });

        PosSession.CambioModoCaja += _alCambiarModoCaja;
    }


    [RelayCommand]
    private async Task EnviarACobroAsync()
    {
        NovaCoreESDM.Services.Diagnostico.MonitorBloqueos.Marcar("enviar a cobro");
        MensajeError = string.Empty;

        // Caja rápida: aquí se vende y se cobra, no se envía a otra caja.
        if (ModoCajaRapida && !PosSession.CajaSoloVende)
            return;

        if (_enviandoACobro)
            return;

        if (Carrito.Count == 0 || !HayVentaActiva)
        {
            MensajeError = "No hay productos para enviar a cobro.";
            return;
        }

        if (EstaProcesandoVenta || Carrito.Any(d => d.EstaSincronizando))
        {
            MensajeError = "Espera un momento: se está registrando el último producto.";
            return;
        }

        if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        {
            MensajeError =
                "Para enviar el ticket a otra caja se necesita internet. " +
                "La venta queda guardada en esta caja; cuando regrese la conexión podrás enviarla.";
            return;
        }

        if (MontoPagadoActual > 0m)
        {
            MensajeError = "Esta venta ya tiene un pago registrado; no se puede enviar a otra caja.";
            return;
        }

        _enviandoACobro = true;
        EstaProcesandoVenta = true;

        try
        {
            var cajas = await _cobroTicketsService.ObtenerCajasCobroAsync();

            if (!cajas.Ok)
            {
                MensajeError = cajas.Msg ?? "No fue posible consultar las cajas de cobro.";
                return;
            }

            var lista = cajas.Data ?? new List<CajaCobro>();

            if (lista.Count == 0)
            {
                // El servidor explica por qué no hay destino (p. ej. ninguna
                // CAJA-MAESTRA con turno abierto); si no lo dice, el texto de siempre.
                MensajeError = !string.IsNullOrWhiteSpace(cajas.Msg) &&
                               !string.Equals(cajas.Msg.Trim(), "OK", StringComparison.OrdinalIgnoreCase)
                    ? cajas.Msg.Trim()
                    : "No hay cajas con turno abierto en esta sucursal para cobrar. " +
                      "Pide que abran turno en una caja de cobro.";
                return;
            }

            // La ventana se muestra sin el candado de «procesando».
            EstaProcesandoVenta = false;

            var eleccion = SolicitarCajaDestino is null
                ? null
                : await SolicitarCajaDestino(lista);

            if (eleccion is null)
                return;

            var destino = eleccion.Value.Caja;
            var pedido = eleccion.Value.Datos;

            EstaProcesandoVenta = true;

            // Lo que se imprime en el pase (antes de limpiar la venta).
            var productos = Carrito
                .Select(d => new TicketVentaDetalle
                {
                    Producto = d.Producto.Nombre,
                    Presentacion = d.TextoPresentacion,
                    Cantidad = d.Cantidad,
                    PrecioUnitario = d.PrecioUnitario,
                    Importe = d.Importe
                })
                .ToList();

            var cliente = pedido.Cliente?.Nombre ?? ClientePosSeleccionado?.Nombre ?? string.Empty;
            var total = Total;

            var enviada = await _cobroTicketsService.EnviarAsync(IdVentaActual, destino.Id, pedido);

            if (!enviada.Ok || enviada.Data is null)
            {
                var mensaje = enviada.Msg ?? "No fue posible enviar el ticket.";

                // Pudo quedar enviado aunque no llegó bien la respuesta: se
                // vuelve a leer la venta del servidor (si ya se envió, se limpia).
                EstaProcesandoVenta = false;
                await CargarVentaActualAsync();

                MensajeError = Carrito.Count == 0
                    ? "El ticket sí se envió, pero no se pudo imprimir el pase. Revisa en la caja de cobro."
                    : mensaje;
                return;
            }

            var datos = enviada.Data;
            var cajaDestino = datos.CajaDestino?.Codigo ?? destino.Codigo;

            // El ticket YA está en la otra caja: esta queda lista para el
            // siguiente cliente ANTES de imprimir. El pase se imprime aparte
            // (1.3.6): si la impresora tarda o no responde, la captura sigue.
            var pase = new TicketVentaService.DatosPase
            {
                NumeroPase = string.IsNullOrWhiteSpace(datos.NumeroPase) ? datos.IdVenta.ToString() : datos.NumeroPase,
                CodigoPase = string.IsNullOrWhiteSpace(datos.CodigoPase) ? $"PASE-{datos.IdVenta}" : datos.CodigoPase,
                CajaDestino = cajaDestino,
                CajaOrigen = PosSession.CodigoCaja,
                Vendedor = PosSession.NombreUsuario,
                Cliente = cliente,
                RequiereFactura = pedido.RequiereFactura,
                Alias = pedido.Alias,
                LugarEntrega = pedido.LugarEntrega,
                Total = datos.Total > 0m ? datos.Total : total,
                Productos = productos
            };

            var textoEnvio =
                $"Pase {datos.NumeroPase} enviado a {cajaDestino} · ${(datos.Total > 0m ? datos.Total : total):N2}";

            LimpiarVentaEnviada();
            MostrarAviso(textoEnvio);

            _ = ImprimirPaseEnviadoAsync(pase, textoEnvio);
        }
        catch (Exception ex)
        {
            MensajeError = $"No fue posible enviar el ticket: {ex.Message}";
        }
        finally
        {
            EstaProcesandoVenta = false;
            _enviandoACobro = false;
        }
    }


    /// <summary>En cajas sin impresora el aviso completo sale una sola vez por sesión.</summary>
    private static bool _avisoSinImpresoraMostrado;

    /// <summary>
    /// Imprime el pase sin detener la captura. Si no se pudo, actualiza el
    /// aviso (sin impresora configurada: solo la primera vez).
    /// </summary>
    private async Task ImprimirPaseEnviadoAsync(TicketVentaService.DatosPase pase, string textoEnvio)
    {
        var impreso = false;
        var motivo = string.Empty;
        var sinImpresora = false;

        try
        {
            impreso = await _ticketVentaService.ImprimirPaseAsync(pase);
        }
        catch (ImpresoraNoConfiguradaException)
        {
            sinImpresora = true;
            motivo = " (no hay impresora configurada en este equipo: Configuración > Impresora)";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"PASE ENVIADO PERO NO IMPRESO: {ex.Message}");
        }

        if (impreso)
            return;

        if (sinImpresora && _avisoSinImpresoraMostrado)
            return;

        if (sinImpresora)
            _avisoSinImpresoraMostrado = true;

        MostrarAviso(
            $"{textoEnvio}. No se pudo imprimir el pase{motivo}: el cliente da el número {pase.NumeroPase} en la caja.");
    }


    // =========================================================
    // MIS NOTAS ENVIADAS: REGRESAR UNA NOTA PARA EDITARLA
    // =========================================================

    /// <summary>La vista abre «Mis notas enviadas» (Shift+F6 o el botón del ticket).</summary>
    public event Action? SolicitarMisNotas;

    [RelayCommand]
    private void AbrirMisNotas()
    {
        // Caja rápida: no se envían notas, así que no hay notas que regresar.
        if (ModoCajaRapida)
            return;

        SolicitarMisNotas?.Invoke();
    }


    /// <summary>
    /// El cliente quiere cambiar su compra: la nota enviada vuelve a esta
    /// caja como la venta en curso (ENVIADA: se regresa y se abre; REGRESADA:
    /// solo se abre). Después se edita y se vuelve a enviar con F6.
    /// </summary>
    /// <summary>Venta que estorba al editar una nota (409 VENTA_EN_CURSO): se carga esa.</summary>
    private int _idVentaEnCursoAMostrar;


    public async Task<bool> EditarNotaEnviadaAsync(MiEnvio nota, string? motivo)
    {
        MensajeError = string.Empty;

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para editar la nota.";
            return false;
        }

        if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        {
            MensajeError = "Para editar una nota enviada se necesita internet.";
            return false;
        }

        if (Carrito.Count > 0 || EstaProcesandoVenta)
        {
            MensajeError = "Termina, envía o cancela la venta que tienes en curso antes de editar otra nota.";
            return false;
        }

        NotaRegresada? ventaQueEstorba = null;

        EstaProcesandoVenta = true;

        try
        {
            var respuesta = nota.EsRegresada
                ? await _cobroTicketsService.RetomarAsync(nota.IdVenta)
                : await _cobroTicketsService.RegresarAsync(nota.IdVenta, motivo, abrir: true);

            if (!respuesta.Ok)
            {
                MensajeError = respuesta.Msg ?? "No fue posible abrir la nota para editarla.";

                // Otra venta de esta caja (oculta) no deja abrir la nota: se
                // abre en pantalla para que la terminen o la cancelen.
                if (respuesta.Codigo == "VENTA_EN_CURSO" && respuesta.Data is { IdVentaEnCurso: > 0 } bloqueo)
                    ventaQueEstorba = bloqueo;
                else
                    return false;
            }
        }
        finally
        {
            EstaProcesandoVenta = false;
        }

        if (ventaQueEstorba is not null)
        {
            _idVentaEnCursoAMostrar = ventaQueEstorba.IdVentaEnCurso ?? 0;
            try
            {
                await CargarVentaActualAsync();
            }
            finally
            {
                _idVentaEnCursoAMostrar = 0;
            }

            var folio = string.IsNullOrWhiteSpace(ventaQueEstorba.FolioEnCurso) ? string.Empty : $" {ventaQueEstorba.FolioEnCurso}";
            MensajeError =
                $"Esta caja tenía otra venta sin terminar{folio}; ya está en pantalla. " +
                $"Termínala, envíala o cancélala y vuelve a abrir la nota {nota.NumeroPase}.";
            return false;
        }

        // Queda como la venta en curso de esta caja, con sus productos.
        await CargarVentaActualAsync();

        MostrarAviso(
            $"Nota {nota.NumeroPase} abierta para editar. Cuando termines, envíala con F6: " +
            "se imprime un pase nuevo y el anterior ya no sirve.");

        return true;
    }


    private void LimpiarVentaEnviada()
    {
        EnvioActual = null;
        IdVentaActual = 0;
        UuidVentaActual = string.Empty;
        FolioVentaActual = string.Empty;
        MontoPagadoActual = 0m;
        SaldoActual = 0m;

        Carrito.Clear();
        ClientePosSeleccionado = null;

        ActualizarTotales();
    }


    /// <summary>
    /// La caja que cobra abre un ticket enviado (id de la lista o pase
    /// escaneado). Queda como la venta actual de esta caja. true = se abrió.
    /// </summary>
    public async Task<bool> TomarTicketEnviadoAsync(int idVenta, string? codigoPase = null)
    {
        MensajeError = string.Empty;

        if (PosSession.CajaSoloVende)
        {
            MensajeError = "Esta caja solo vende: los tickets se cobran en otra caja.";
            return false;
        }

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para cobrar tickets.";
            return false;
        }

        if (EsVentaSinConexion || !ConexionService.EstaEnLinea)
        {
            MensajeError = "Para abrir un ticket de otra caja se necesita internet.";
            return false;
        }

        if (Carrito.Count > 0)
        {
            MensajeError =
                "Termina o cancela la venta actual antes de abrir un ticket enviado.";
            return false;
        }

        if (EstaProcesandoVenta)
        {
            MensajeError = "Espera un momento: hay una operación en curso.";
            return false;
        }

        EstaProcesandoVenta = true;

        try
        {
            var tomada = await _cobroTicketsService.TomarAsync(idVenta, codigoPase);

            if (!tomada.Ok)
            {
                MensajeError = tomada.Msg ?? "No fue posible abrir el ticket.";
                return false;
            }
        }
        finally
        {
            EstaProcesandoVenta = false;
        }

        // Se carga tal como está en el servidor: productos, cliente y precios.
        await CargarVentaActualAsync();

        return true;
    }
}
