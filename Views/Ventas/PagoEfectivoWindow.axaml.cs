using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Ventas;

public partial class PagoEfectivoWindow : Window
{
    public decimal TotalVenta { get; }

    public decimal CantidadRecibida { get; private set; }

    public decimal ImporteAplicado { get; private set; }

    public decimal Cambio { get; private set; }


    /// <param name="totalVenta">Lo que toca cobrar en este pago (todo, o la parte del pago dividido).</param>
    /// <param name="saldoVenta">Lo que falta de toda la venta: si el cliente da más
    /// que <paramref name="totalVenta"/>, el efectivo se aplica a la venta hasta
    /// este tope y solo lo que sobre es cambio.</param>
    public PagoEfectivoWindow(
        decimal totalVenta,
        decimal saldoVenta = 0m)
    {
        InitializeComponent();

        TotalVenta =
            totalVenta;

        _saldoVenta = Math.Max(saldoVenta, totalVenta);

        TextoTotal.Text =
            $"${totalVenta:N2}";

        Opened +=
            (_, _) =>
            {
                CantidadRecibidaTextBox.Focus();
                CantidadRecibidaTextBox.SelectAll();
            };
    }


    // Lo que falta de toda la venta (>= TotalVenta).
    private readonly decimal _saldoVenta;


    private void CantidadRecibida_TextChanged(
        object? sender,
        TextChangedEventArgs e)
    {

        if (sender is TextBox textBox)
        {
            var textoOriginal = textBox.Text ?? string.Empty;

            var textoLimpio = Regex.Replace(textoOriginal, "[^0-9.]", "");

            // 2. Controlar que no haya múltiples puntos
            int primerPunto = textoLimpio.IndexOf('.');
            if (primerPunto >= 0)
            {
                textoLimpio = textoLimpio.Substring(0, primerPunto + 1) + 
                              textoLimpio.Substring(primerPunto + 1).Replace(".", "");
            }

            if (textoOriginal != textoLimpio)
            {
                var posicionCursor = textBox.CaretIndex;
                textBox.Text = textoLimpio;
                textBox.CaretIndex = Math.Max(0, posicionCursor - (textoOriginal.Length - textoLimpio.Length));
                return; 
            }
        }

        TextoMensaje.Text =
            string.Empty;

        if (
            !decimal.TryParse(
                CantidadRecibidaTextBox.Text,
                NumberStyles.Number,
                // El campo solo deja números y punto: con la cultura del
                // equipo (p. ej. coma decimal) «1000.50» se leía mal.
                CultureInfo.InvariantCulture,
                out var recibido)
        )
        {
            CantidadRecibida =
                0;

            Cambio =
                0;

            TextoCambio.Text =
                "$0.00";

            ConfirmarButton.IsEnabled =
                false;

            return;
        }


        CantidadRecibida =
            recibido;

        if (recibido <= 0)
        {
            ImporteAplicado =
                0;

            Cambio =
                0;

            TextoCambio.Text =
                "$0.00";

            ConfirmarButton.IsEnabled =
                false;

            return;
        }

        if (recibido < TotalVenta)
        {
            ImporteAplicado =
                recibido;

            Cambio =
                0;

            TextoCambio.Text =
                "$0.00";

            ConfirmarButton.IsEnabled =
                true;

            TextoMensaje.Text =
                $"Pago parcial: se aplicarán ${recibido:N2} y quedarán ${(_saldoVenta - recibido):N2} por cobrar.";

            return;
        }

        // El efectivo se aplica a la venta hasta lo que falte de TODA la
        // venta; solo lo que sobre es cambio. (Antes, con un pago dividido,
        // 20,000 recibidos para una parte de 10,000 daban 10,000 de «cambio»
        // y la venta quedaba abierta.)
        ImporteAplicado =
            Math.Min(recibido, _saldoVenta);

        Cambio =
            recibido -
            ImporteAplicado;

        TextoCambio.Text =
            $"${Cambio:N2}";

        ConfirmarButton.IsEnabled =
            true;

        if (ImporteAplicado > TotalVenta)
            TextoMensaje.Text = ImporteAplicado >= _saldoVenta
                ? $"Se aplican ${ImporteAplicado:N2} en efectivo: se paga toda la venta."
                : $"Se aplican ${ImporteAplicado:N2} en efectivo. Quedan ${_saldoVenta - ImporteAplicado:N2} por cobrar.";
    }


    // =========================================================
    // MONTOS RÁPIDOS
    // =========================================================
    //
    // Solo escriben el monto en el campo; el cálculo del cambio
    // lo sigue haciendo CantidadRecibida_TextChanged.
    // =========================================================

    private void MontoRapido_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (sender is not Button { Tag: string valor })
            return;

        var monto =
            valor == "exacto"
                ? TotalVenta
                : decimal.Parse(
                    valor,
                    CultureInfo.InvariantCulture);

        CantidadRecibidaTextBox.Text =
            monto.ToString(
                "0.00",
                CultureInfo.InvariantCulture);

        CantidadRecibidaTextBox.Focus();

        CantidadRecibidaTextBox.CaretIndex =
            CantidadRecibidaTextBox.Text.Length;
    }


    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(false);
    }


    private void Confirmar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (CantidadRecibida <= 0)
            return;


        Close(true);
    }
}