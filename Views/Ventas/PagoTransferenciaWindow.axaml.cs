using System.Collections.Generic;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;

using NovaCoreESDM.Models.Ventas;
using NovaCoreESDM.Services.Transferencias;

namespace NovaCoreESDM.Views.Ventas;

public partial class PagoTransferenciaWindow : Window
{
    public decimal TotalVenta { get; }

    /// <summary>Cuenta a la que transfirió el cliente (null = no hay catálogo).</summary>
    public CuentaTransferencia? CuentaElegida { get; private set; }

    /// <summary>Nombre del cliente que transfirió (obligatorio: sale en el ticket).</summary>
    public string NombreCliente { get; private set; } = string.Empty;

    private List<CuentaTransferencia> _cuentas = new();


    /// <summary>true = pago por DEPÓSITO bancario (mismos datos que transferencia).</summary>
    public bool EsDeposito { get; }

    private string Palabra => EsDeposito ? "depósito" : "transferencia";


    public PagoTransferenciaWindow(
        decimal totalVenta,
        string? nombreCliente = null,
        bool esDeposito = false)
    {
        InitializeComponent();

        EsDeposito = esDeposito;

        if (esDeposito)
        {
            Title = "Pago por depósito";
            TextoEtiqueta.Text = "DEPÓSITO BANCARIO";
            TextoTituloTotal.Text = "Total a depositar";
            CajaNombreCliente.Watermark = "Quien hizo el depósito";
            TextoPreguntaCuenta.Text = "¿A qué cuenta depositó el cliente?";
            TextoVerifica.Text = "Confirma únicamente cuando hayas comprobado que el depósito fue recibido en la cuenta.";
            TextoTeclaConfirmar.Text = "Confirmar depósito";
            TextoBotonConfirmar.Text = "Confirmar depósito";
            TextoSinCuentas.Text = "No hay cuentas configuradas para el punto de venta. Pide al administrador que las marque en Catálogos › Bancos. Puedes registrar el depósito sin elegir cuenta.";
        }

        CajaNombreCliente.Text = nombreCliente?.Trim() ?? string.Empty;


        TotalVenta =
            totalVenta;


        TextoTotal.Text =
            $"${totalVenta:N2}";

        Opened += async (_, _) =>
        {
            CajaNombreCliente.Focus();
            CajaNombreCliente.CaretIndex = CajaNombreCliente.Text?.Length ?? 0;
            await CargarCuentasAsync();
        };
    }


    // =========================================================
    // CUENTAS DE LA EMPRESA (Catálogos › Bancos, visibles en POS)
    // =========================================================

    private async Task CargarCuentasAsync()
    {
        _cuentas = await CuentasTransferenciaService.ObtenerAsync();

        TextoCargandoCuentas.IsVisible = false;
        TextoSinCuentas.IsVisible = _cuentas.Count == 0;
        ListaCuentas.IsVisible = _cuentas.Count > 0;
        ListaCuentas.ItemsSource = _cuentas;

        // Con una sola cuenta, ya queda elegida.
        if (_cuentas.Count == 1)
            ListaCuentas.SelectedIndex = 0;

        TextoEmpresa.Text = _cuentas.Count > 1 ? "Elige una" : string.Empty;
    }


    // =========================================================
    // COPIAR CLABE
    // =========================================================

    private async void CopiarClabe_Click(
        object? sender,
        RoutedEventArgs e)
    {
        var clipboard =
            TopLevel.GetTopLevel(this)?.Clipboard;

        var clabe = (sender as Button)?.Tag as string;

        if (clipboard is null ||
            string.IsNullOrWhiteSpace(clabe))
            return;

        await clipboard.SetTextAsync(
            clabe.Replace(" ", string.Empty));

        if (sender is Button boton)
        {
            boton.Content =
                "¡Copiada!";

            await Task.Delay(2000);

            boton.Content =
                "Copiar";
        }
    }


    // =========================================================
    // REGRESAR
    // =========================================================

    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(false);
    }


    // =========================================================
    // CONFIRMAR TRANSFERENCIA
    // =========================================================

    private async void Confirmar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        // Evitar doble clic.
        if (!ConfirmarButton.IsEnabled)
            return;

        // El nombre del cliente es obligatorio: sale en el ticket.
        var nombre = System.Text.RegularExpressions.Regex.Replace(
            CajaNombreCliente.Text ?? string.Empty, @"\s+", " ").Trim().ToUpperInvariant();

        if (nombre.Length < 3)
        {
            TextoMensaje.Text = $"Escribe el nombre del cliente que hizo el {Palabra}.";
            CajaNombreCliente.Focus();
            return;
        }

        NombreCliente = nombre.Length > 60 ? nombre[..60].Trim() : nombre;

        // Con cuentas en el catálogo, hay que decir a cuál transfirió.
        CuentaElegida = ListaCuentas.SelectedItem as CuentaTransferencia;

        if (_cuentas.Count > 0 && CuentaElegida is null)
        {
            TextoMensaje.Text = EsDeposito ? "Elige la cuenta a la que depositó el cliente." : "Elige la cuenta a la que transfirió el cliente.";
            ListaCuentas.Focus();
            return;
        }


        // =====================================================
        // CONFIRMACIÓN FINAL
        // =====================================================

        var confirmacion =
            new ConfirmarTransferenciaWindow(
                TotalVenta,
                EsDeposito
            );


        var owner =
            this;


        var confirmado =
            await confirmacion
                .ShowDialog<bool>(
                    owner
                );


        if (!confirmado)
            return;


        // =====================================================
        // MOSTRAR PROCESAMIENTO
        // =====================================================

        ConfirmarButton.IsEnabled =
            false;

        CancelarButton.IsEnabled =
            false;

        ProcesandoPanel.IsVisible =
            true;

        TextoMensaje.Text =
            string.Empty;

        TextoProcesando.Text =
            $"Preparando registro de {Palabra}...";


        /*
         * Permitimos que Avalonia alcance a renderizar
         * el indicador antes de cerrar esta ventana.
         *
         * El registro real se realiza después en VentasView.
         */
        await Task.Delay(250);


        // =====================================================
        // CONFIRMADO
        // =====================================================

        Close(true);
    }
}