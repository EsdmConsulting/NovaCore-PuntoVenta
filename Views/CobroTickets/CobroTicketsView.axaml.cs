using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Models.CobroTickets;
using NovaCoreESDM.ViewModels.CobroTickets;

namespace NovaCoreESDM.Views.CobroTickets;

public partial class CobroTicketsView : UserControl
{
    /// <summary>Mientras la pantalla está abierta, la lista se actualiza sola.</summary>
    private readonly DispatcherTimer _temporizador = new() { Interval = TimeSpan.FromSeconds(20) };

    private CobroTicketsViewModel? _viewModel;

    /// <summary>Llegó e imprimió un pase nuevo: refrescar sin esperar los 20 s.</summary>
    private void AlImprimirPase() =>
        Dispatcher.UIThread.Post(async () =>
        {
            if (_viewModel is not null)
                await _viewModel.ActualizarEnSegundoPlanAsync();
        });


    public CobroTicketsView()
    {
        AvaloniaXamlLoader.Load(this);

        _temporizador.Tick += async (_, _) =>
        {
            if (_viewModel is not null)
                await _viewModel.ActualizarEnSegundoPlanAsync();
        };

        if (this.FindControl<TextBox>("PaseTextBox") is { } pase)
        {
            pase.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || _viewModel is null)
                    return;

                e.Handled = true;
                _viewModel.AbrirPaseCommand.Execute(null);
            };
        }

        KeyDown += async (_, e) =>
        {
            if (e.Key == Key.F5 && _viewModel is not null)
            {
                e.Handled = true;
                await _viewModel.CargarAsync();
            }
            else if (e.Key == Key.F2 && _viewModel is not null)
            {
                // Cambia entre tickets enviados y pedidos por anticipado.
                e.Handled = true;
                _viewModel.VerPedidos = !_viewModel.VerPedidos;
            }
        };
    }


    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);

        if (_viewModel is not null)
        {
            _viewModel.SolicitarMotivoCancelacion = null;
            _viewModel.SolicitarConfirmacionRegresar = null;
            _viewModel.SolicitarVerTicket = null;
        }

        _viewModel = DataContext as CobroTicketsViewModel;

        if (_viewModel is not null)
        {
            _viewModel.SolicitarMotivoCancelacion = PedirMotivoAsync;
            _viewModel.SolicitarConfirmacionRegresar = ConfirmarRegresarAsync;
            _viewModel.SolicitarVerTicket = VerTicketAsync;
        }
    }


    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _temporizador.Start();
        NovaCoreESDM.Services.CobroTickets.ImpresionAutomaticaCaja.Imprimio += AlImprimirPase;

        Dispatcher.UIThread.Post(
            () => this.FindControl<TextBox>("PaseTextBox")?.Focus(),
            DispatcherPriority.Background);
    }


    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _temporizador.Stop();
        NovaCoreESDM.Services.CobroTickets.ImpresionAutomaticaCaja.Imprimio -= AlImprimirPase;
        base.OnDetachedFromVisualTree(e);
    }


    /// <summary>
    /// El ticket como impreso; Cobrar abre aquí mismo la ventana de cobro
    /// (la misma de Nueva venta), sin salir de «Cobro de tickets».
    /// </summary>
    private async Task VerTicketAsync(TicketEnviado ticket)
    {
        if (_viewModel is null ||
            TopLevel.GetTopLevel(this) is not Window owner)
            return;

        var ventana = new TicketEnviadoWindow(ticket);
        await ventana.ShowDialog(owner);

        switch (ventana.Accion)
        {
            case AccionTicketEnviado.CancelarVenta:
                await _viewModel.CancelarDesdeTicketAsync(ticket);
                break;

            case AccionTicketEnviado.Editar:
                await _viewModel.EditarAsync(ticket);
                break;

            case AccionTicketEnviado.Cobrar:
                if (!await _viewModel.TomarParaCobrarAsync(ticket))
                    return;

                var flujo = new NovaCoreESDM.Views.Ventas.FlujoCobro(
                    _viewModel.VentaAparte,
                    () => TopLevel.GetTopLevel(this) as Window);

                flujo.Suscribir();

                try
                {
                    await flujo.CobrarAsync();
                }
                finally
                {
                    flujo.Desuscribir();
                }

                await _viewModel.DespuesDeCobrarAsync(ticket);
                break;
        }
    }


    private async Task<string?> ConfirmarRegresarAsync(TicketEnviado ticket)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var origen = ticket.CajaOrigen?.Codigo;
        var ventana = new RegresarNotaWindow(
            $"{(ticket.EsPedido ? "Pedido" : "Pase")} {ticket.NumeroPase} · ${ticket.Total:N2}",
            "La nota regresa a " + (string.IsNullOrWhiteSpace(origen) ? "la caja que la envió" : origen) +
            " para que la editen y la vuelvan a enviar. El pase que trae el cliente deja de servir: " +
            "al reenviarla se imprime uno nuevo.",
            "Regresar (Enter)");

        return await ventana.ShowDialog<bool>(owner) ? ventana.Motivo : null;
    }


    private async Task<string?> PedirMotivoAsync(TicketEnviado ticket)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return null;

        var ventana = new CancelarTicketEnviadoWindow(ticket);

        var aceptado = await ventana.ShowDialog<bool>(owner);

        return aceptado ? ventana.Motivo : null;
    }


    private async void FacturasPendientes_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (TopLevel.GetTopLevel(this) is not Window owner)
            return;

        await new NovaCoreESDM.Views.Facturacion.FacturasPendientesWindow().ShowDialog(owner);
    }
}
