using System;

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Revisión antes de registrar un pago con tarjeta capturado a mano:
/// tipo (crédito/débito), autorización y nombre del cliente. true = confirmar,
/// false = regresar a corregir.
/// </summary>
public partial class ConfirmarTarjetaWindow : Window
{
    // Un Enter que venga de la ventana anterior no debe confirmar solo.
    private readonly DateTime _abierta = DateTime.UtcNow;


    public ConfirmarTarjetaWindow() : this(0m, false, string.Empty, string.Empty, string.Empty, null) { }


    public ConfirmarTarjetaWindow(
        decimal importe,
        bool esDebito,
        string autorizacion,
        string nombreCliente,
        string ultimosDigitos,
        string? terminal,
        string? etiquetaAutorizacion = null)
    {
        InitializeComponent();

        if (!string.IsNullOrWhiteSpace(etiquetaAutorizacion))
            EtiquetaAutorizacion.Text = etiquetaAutorizacion;

        TextoImporte.Text = $"${importe:N2}";
        TextoTerminal.Text = string.IsNullOrWhiteSpace(terminal) ? "Pago con tarjeta" : $"Terminal: {terminal}";

        TextoTipo.Text = esDebito ? "DÉBITO" : "CRÉDITO";
        TextoTipo.Foreground = Brush.Parse(esDebito ? "#0F766E" : "#1D4ED8");
        ChipTipo.Background = Brush.Parse(esDebito ? "#E6F7F4" : "#E8EFFF");

        TextoAutorizacion.Text = autorizacion;

        if (string.IsNullOrWhiteSpace(nombreCliente))
        {
            TextoCliente.Text = "Sin capturar";
            TextoCliente.Foreground = Brush.Parse("#B45309");
        }
        else
        {
            TextoCliente.Text = nombreCliente;
        }

        var hayDigitos = !string.IsNullOrWhiteSpace(ultimosDigitos);
        TextoDigitos.Text = hayDigitos ? $"**** {ultimosDigitos}" : string.Empty;
        FilaDigitos.IsVisible = hayDigitos;
        SeparadorDigitos.IsVisible = hayDigitos;

        Opened += (_, _) =>
            Dispatcher.UIThread.Post(() => BotonConfirmar.Focus(), DispatcherPriority.Input);
    }


    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Enter && (DateTime.UtcNow - _abierta).TotalMilliseconds < 400)
        {
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }


    /// <summary>Para pantallas (abonos, saldos): abre la revisión sobre su ventana.</summary>
    public static async System.Threading.Tasks.Task<bool> RevisarAsync(
        Avalonia.Visual desde, decimal importe, bool esDebito, string referencia, string cliente)
    {
        if (TopLevel.GetTopLevel(desde) is not Window owner)
            return true;

        return await new ConfirmarTarjetaWindow(
                importe, esDebito, referencia, cliente, string.Empty, null, "Autorización / referencia")
            .ShowDialog<bool>(owner);
    }


    private void Corregir_Click(object? sender, RoutedEventArgs e) => Close(false);

    private void Confirmar_Click(object? sender, RoutedEventArgs e) => Close(true);
}
