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


    public PagoEfectivoWindow(
        decimal totalVenta)
    {
        InitializeComponent();

        TotalVenta =
            totalVenta;

        TextoTotal.Text =
            $"${totalVenta:N2}";

        _parteEfectivo = totalVenta;
        ParteEfectivoTextBox.Text =
            totalVenta.ToString("0.00", CultureInfo.InvariantCulture);


        Opened +=
            (_, _) =>
            {
                CantidadRecibidaTextBox.Focus();
                CantidadRecibidaTextBox.SelectAll();
            };
    }


    // Pago mixto: lo que se cobra en efectivo (el resto va con otro método).
    // Por defecto es todo el saldo, como antes.
    private decimal _parteEfectivo;

    private void ParteEfectivo_TextChanged(
        object? sender,
        TextChangedEventArgs e)
    {
        var texto = Regex.Replace(ParteEfectivoTextBox.Text ?? string.Empty, "[^0-9.]", "");

        _parteEfectivo =
            decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var parte) && parte > 0m
                ? Math.Min(Math.Round(parte, 2), TotalVenta)
                : TotalVenta;

        // Recalcula el cambio con lo que ya está escrito en «Efectivo recibido».
        CantidadRecibida_TextChanged(CantidadRecibidaTextBox, e);
    }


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

        var parte = _parteEfectivo > 0m ? _parteEfectivo : TotalVenta;

        if (recibido < parte)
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
                $"Pago parcial: se aplicarán ${recibido:N2} y quedará un saldo de ${(TotalVenta - recibido):N2}.";

            return;
        }

        // Se cobra la parte en efectivo y se da cambio de lo que sobre.
        ImporteAplicado =
            parte;

        Cambio =
            recibido -
            parte;

        TextoCambio.Text =
            $"${Cambio:N2}";

        ConfirmarButton.IsEnabled =
            true;

        if (parte < TotalVenta)
            TextoMensaje.Text =
                $"Se cobran ${parte:N2} en efectivo (cambio ${Cambio:N2}). " +
                $"Quedan ${TotalVenta - parte:N2} para cobrar con tarjeta u otro método.";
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
                ? (_parteEfectivo > 0m ? _parteEfectivo : TotalVenta)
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