using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.CobroTickets;

namespace NovaCoreESDM.ViewModels.CobroTickets;

/// <summary>
/// «Cobro de tickets»: los tickets que las cajas que solo venden enviaron a
/// esta caja. Se abren (de la lista o escaneando el pase) para cobrarlos
/// como una venta normal, o se cancelan si el cliente se fue.
/// </summary>
public partial class CobroTicketsViewModel : ViewModelBase
{
    private readonly CobroTicketsService _servicio = new();

    private List<TicketEnviado> _todos = new();

    public ObservableCollection<TicketEnviado> Tickets { get; } = new();

    [ObservableProperty]
    private string _textoBusqueda = string.Empty;

    /// <summary>Campo para escanear o escribir el pase (PASE-123 o el número).</summary>
    [ObservableProperty]
    private string _codigoPase = string.Empty;

    [ObservableProperty]
    private bool _estaCargando;

    [ObservableProperty]
    private string _mensajeError = string.Empty;

    [ObservableProperty]
    private string _mensajeInfo = string.Empty;

    [ObservableProperty]
    private DateTime? _ultimaActualizacion;

    /// <summary>Pestaña «Pedidos por anticipado» (SQL 235) en lugar de los tickets enviados.</summary>
    [ObservableProperty]
    private bool _verPedidos;

    partial void OnVerPedidosChanged(bool value) => AplicarFiltro();

    [RelayCommand]
    private void MostrarTickets() => VerPedidos = false;

    [RelayCommand]
    private void MostrarPedidos() => VerPedidos = true;

    public int ConteoTicketsEnviados => _todos.Count(t => !t.EsPedido);

    public int ConteoPedidos => _todos.Count(t => t.EsPedido);

    public string TextoPestanaTickets => $"Tickets enviados ({ConteoTicketsEnviados})";

    public string TextoPestanaPedidos => $"Pedidos por anticipado ({ConteoPedidos})";

    private IEnumerable<TicketEnviado> DeLaPestana => _todos.Where(t => t.EsPedido == VerPedidos);


    /// <summary>Abre el ticket en Nueva venta (VentasViewModel.TomarTicketEnviadoAsync + navegar).</summary>
    public Func<int, string?, Task<(bool Ok, string? Mensaje)>>? AbrirTicket { get; set; }

    /// <summary>La venta actual de la caja (el ticket se toma y se cobra con ella).</summary>
    public NovaCoreESDM.ViewModels.Ventas.VentasViewModel? Ventas { get; set; }

    /// <summary>
    /// Venta aparte para cobrar el ticket sin tocar la venta del carrito
    /// (Nueva venta puede tener otra en curso).
    /// </summary>
    public NovaCoreESDM.ViewModels.Ventas.VentasViewModel VentaAparte { get; } = new();

    /// <summary>La vista muestra el ticket (como impreso) y, si el cajero quiere, lo cobra ahí mismo.</summary>
    public Func<TicketEnviado, Task>? SolicitarVerTicket { get; set; }

    /// <summary>La vista pide el motivo para cancelar (null = no cancelar).</summary>
    public Func<TicketEnviado, Task<string?>>? SolicitarMotivoCancelacion { get; set; }

    /// <summary>Confirma «Regresar a quien la envió»: motivo (vacío vale) o null si canceló.</summary>
    public Func<TicketEnviado, Task<string?>>? SolicitarConfirmacionRegresar { get; set; }


    public bool EsCajaSoloVende => PosSession.CajaSoloVende;

    public bool TieneTickets => Tickets.Count > 0;

    public bool SinTickets => !EstaCargando && !DeLaPestana.Any() && !EsCajaSoloVende && !VerPedidos;

    public bool SinPedidos => !EstaCargando && !DeLaPestana.Any() && !EsCajaSoloVende && VerPedidos;

    public bool SinResultados => !EstaCargando && DeLaPestana.Any() && Tickets.Count == 0;

    public string TextoConteo =>
        VerPedidos
            ? (ConteoPedidos == 1 ? "1 pedido en surtido" : $"{ConteoPedidos} pedidos en surtido")
            : (ConteoTicketsEnviados == 1 ? "1 ticket en espera" : $"{ConteoTicketsEnviados} tickets en espera");

    public decimal TotalEnEspera => DeLaPestana.Sum(t => t.Total);

    public string TextoActualizacion =>
        UltimaActualizacion is { } fecha ? $"Actualizado {fecha:HH:mm:ss}" : string.Empty;


    partial void OnTextoBusquedaChanged(string value) => AplicarFiltro();

    partial void OnEstaCargandoChanged(bool value) => Notificar();

    partial void OnUltimaActualizacionChanged(DateTime? value) =>
        OnPropertyChanged(nameof(TextoActualizacion));


    public async Task IniciarAsync()
    {
        MensajeInfo = string.Empty;
        OnPropertyChanged(nameof(EsCajaSoloVende));
        await CargarAsync();
    }


    [RelayCommand]
    public async Task CargarAsync() => await CargarInternoAsync(silencioso: false);


    /// <summary>Recarga cada 20 s mientras la pantalla está abierta.</summary>
    public async Task ActualizarEnSegundoPlanAsync()
    {
        if (!EstaCargando)
            await CargarInternoAsync(silencioso: true);
    }


    private bool _cargando;

    private async Task CargarInternoAsync(bool silencioso)
    {
        if (_cargando || PosSession.CajaSoloVende || PosSession.IdCaja <= 0)
        {
            Notificar();
            return;
        }

        _cargando = true;

        if (!silencioso)
        {
            EstaCargando = true;
            MensajeError = string.Empty;
        }

        try
        {
            var respuesta = await _servicio.ObtenerEnviadasAsync();

            if (!respuesta.Ok)
            {
                if (!silencioso)
                    MensajeError = respuesta.Msg ?? "No fue posible consultar los tickets.";
                return;
            }

            // Bandeja de pedidos (SQL 235). Un servidor sin la ruta o sin el SQL
            // responde error o disponible:false: la pestaña queda vacía.
            var pedidos = await _servicio.ObtenerPedidosAnticipadosAsync();

            _todos = (respuesta.Data ?? new List<TicketEnviado>())
                .Where(t => !t.EsPedido)
                .Concat(pedidos.Ok ? pedidos.Data ?? new List<TicketEnviado>() : new List<TicketEnviado>())
                .OrderBy(t => DateTime.TryParse(t.FechaEnvio, out var f) ? f : DateTime.MaxValue)
                .ToList();

            UltimaActualizacion = DateTime.Now;

            if (silencioso && MensajeError.Length > 0 && MensajeError.StartsWith("No hay conexión", StringComparison.Ordinal))
                MensajeError = string.Empty;

            AplicarFiltro();
        }
        finally
        {
            _cargando = false;

            if (!silencioso)
                EstaCargando = false;

            Notificar();
        }
    }


    private void AplicarFiltro()
    {
        var palabras = Normalizar(TextoBusqueda).Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Tickets.Clear();

        foreach (var ticket in DeLaPestana.Where(t =>
                     palabras.Length == 0 ||
                     palabras.All(Normalizar(string.Join(' ',
                         t.NumeroPase, t.CodigoPase, t.CajaOrigen?.Codigo, t.CajaOrigen?.Nombre,
                         t.Vendedor, t.Cliente, t.Alias, t.LugarEntrega, t.ClienteRfc, t.TextoTipo,
                         t.ClienteReferencia, t.Telefono, t.Observaciones)).Contains)))
        {
            Tickets.Add(ticket);
        }

        Notificar();
    }


    private void Notificar()
    {
        OnPropertyChanged(nameof(TieneTickets));
        OnPropertyChanged(nameof(SinTickets));
        OnPropertyChanged(nameof(SinPedidos));
        OnPropertyChanged(nameof(ConteoTicketsEnviados));
        OnPropertyChanged(nameof(ConteoPedidos));
        OnPropertyChanged(nameof(TextoPestanaTickets));
        OnPropertyChanged(nameof(TextoPestanaPedidos));
        OnPropertyChanged(nameof(VerPedidos));
        OnPropertyChanged(nameof(SinResultados));
        OnPropertyChanged(nameof(TextoConteo));
        OnPropertyChanged(nameof(TotalEnEspera));
        OnPropertyChanged(nameof(EsCajaSoloVende));
    }


    /// <summary>«Cobrar» en la lista: se ve el ticket y desde ahí se cobra o cancela.</summary>
    [RelayCommand]
    private async Task CobrarAsync(TicketEnviado? ticket)
    {
        if (ticket is null)
            return;

        MensajeError = string.Empty;
        MensajeInfo = string.Empty;

        if (SolicitarVerTicket is not null)
            await SolicitarVerTicket(ticket);
        else
            await AbrirAsync(ticket.IdVenta, ticket.CodigoPase);
    }


    /// <summary>
    /// El cajero eligió Cobrar en la vista del ticket: se toma para cobrarlo
    /// aparte (la venta del carrito de Nueva venta no se toca).
    /// </summary>
    public async Task<bool> TomarParaCobrarAsync(TicketEnviado ticket)
    {
        MensajeError = string.Empty;
        EstaCargando = true;

        try
        {
            if (await VentaAparte.TomarTicketParaCobroAparteAsync(ticket.IdVenta, ticket.CodigoPase, ticket.ComoEnvio()))
                return true;

            MensajeError = string.IsNullOrWhiteSpace(VentaAparte.MensajeError)
                ? "No fue posible abrir el ticket."
                : VentaAparte.MensajeError;

            await CargarInternoAsync(silencioso: true);
            return false;
        }
        finally
        {
            EstaCargando = false;
        }
    }


    /// <summary>
    /// Terminó la ventana de cobro. Si no se pagó (cerró con la ✕), el
    /// ticket regresa a la lista como pendiente de esta caja.
    /// </summary>
    public async Task DespuesDeCobrarAsync(TicketEnviado ticket)
    {
        var cobrado = await VentaAparte.SoltarTicketAparteAsync();

        if (cobrado)
        {
            MensajeInfo = $"{(ticket.EsPedido ? "Pedido" : "Pase")} {ticket.NumeroPase} cobrado.";
        }
        else if (!string.IsNullOrWhiteSpace(VentaAparte.MensajeError))
        {
            MensajeError = VentaAparte.MensajeError;
        }
        else
        {
            MensajeInfo = $"{(ticket.EsPedido ? "Pedido" : "Pase")} {ticket.NumeroPase} sin cobrar: sigue en la lista.";
        }

        await CargarInternoAsync(silencioso: true);
    }


    /// <summary>«Cancelar venta» desde la vista del ticket.</summary>
    public Task CancelarDesdeTicketAsync(TicketEnviado ticket) =>
        CancelarTicketAsync(ticket);


    /// <summary>Enter en el campo del pase: PASE-123, el número de pase o el id.</summary>
    [RelayCommand]
    private async Task AbrirPaseAsync()
    {
        var texto = CodigoPase.Trim();

        if (texto.Length == 0)
            return;

        var id = CobroTicketsService.IdVentaDePase(texto);

        if (id <= 0)
        {
            // Número de pase escrito a mano: se busca en la lista.
            var ticket = _todos.FirstOrDefault(t =>
                string.Equals(t.NumeroPase?.Trim(), texto, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(t.CodigoPase?.Trim(), texto, StringComparison.OrdinalIgnoreCase));

            if (ticket is null)
            {
                MensajeError = $"No hay un ticket en espera con el pase «{texto}».";
                return;
            }

            id = ticket.IdVenta;
        }

        CodigoPase = string.Empty;

        // Si está en la lista, se ve el ticket como en «Cobrar».
        var enLista = _todos.FirstOrDefault(t => t.IdVenta == id);

        if (enLista is null)
        {
            await CargarInternoAsync(silencioso: true);
            enLista = _todos.FirstOrDefault(t => t.IdVenta == id);
        }

        if (enLista is not null && SolicitarVerTicket is not null)
        {
            await SolicitarVerTicket(enLista);
            return;
        }

        await AbrirAsync(id, texto.StartsWith("PASE-", StringComparison.OrdinalIgnoreCase) ? texto : null);
    }


    /// <summary>
    /// «Editar» en la vista del ticket: se toma como la venta actual de esta
    /// caja y se abre en Nueva venta, donde se cambia como cualquier venta
    /// (mismas reglas: quitar productos pide lo de siempre) y se cobra ahí.
    /// </summary>
    public async Task EditarAsync(TicketEnviado ticket)
    {
        MensajeInfo = string.Empty;
        await AbrirAsync(ticket.IdVenta, ticket.CodigoPase);
    }


    private async Task AbrirAsync(int idVenta, string? codigoPase)
    {
        MensajeError = string.Empty;

        if (AbrirTicket is null)
            return;

        EstaCargando = true;

        try
        {
            var (ok, mensaje) = await AbrirTicket(idVenta, codigoPase);

            if (!ok)
            {
                MensajeError = mensaje ?? "No fue posible abrir el ticket.";
                await CargarInternoAsync(silencioso: true);
            }
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private async Task CancelarTicketAsync(TicketEnviado? ticket)
    {
        if (ticket is null || SolicitarMotivoCancelacion is null)
            return;

        MensajeError = string.Empty;

        var motivo = await SolicitarMotivoCancelacion(ticket);

        if (string.IsNullOrWhiteSpace(motivo))
            return;

        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.CancelarEnvioAsync(ticket.IdVenta, motivo.Trim(), null);

            if (!respuesta.Ok)
            {
                MensajeError = respuesta.Msg ?? "No fue posible cancelar el ticket.";
                return;
            }

            MensajeInfo = $"{(ticket.EsPedido ? "Pedido" : "Pase")} {ticket.NumeroPase} cancelado. El inventario apartado se liberó.";
        }
        finally
        {
            EstaCargando = false;
        }

        await CargarInternoAsync(silencioso: false);
    }


    /// <summary>
    /// El cliente quiere cambiar su compra: la nota regresa a la caja que la
    /// envió para editarla y volverla a mandar (el pase impreso deja de servir).
    /// </summary>
    [RelayCommand]
    private async Task RegresarTicketAsync(TicketEnviado? ticket)
    {
        if (ticket is null || SolicitarConfirmacionRegresar is null)
            return;

        MensajeError = string.Empty;

        var motivo = await SolicitarConfirmacionRegresar(ticket);

        if (motivo is null)
            return;

        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.RegresarAsync(ticket.IdVenta, motivo, abrir: false);

            if (!respuesta.Ok)
            {
                MensajeError = respuesta.Msg ?? "No fue posible regresar la nota.";
                return;
            }

            var origen = ticket.CajaOrigen?.Codigo;
            MensajeInfo =
                $"{(ticket.EsPedido ? "Pedido" : "Pase")} {ticket.NumeroPase} regresado" +
                (string.IsNullOrWhiteSpace(origen) ? "" : $" a {origen}") +
                ". Ahí la editan y la vuelven a enviar con un pase nuevo.";
        }
        finally
        {
            EstaCargando = false;
        }

        await CargarInternoAsync(silencioso: false);
    }


    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        var sb = new StringBuilder();

        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            sb.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
        }

        return sb.ToString();
    }
}
