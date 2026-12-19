using System.Globalization;
using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Ventas;

public partial class EditarPesoWindow : Window
{
    public decimal PesoSeleccionado { get; private set; }

    private readonly decimal _pesoActual;

    public EditarPesoWindow(decimal pesoActual)
    {
        InitializeComponent();

        _pesoActual = pesoActual;
        PesoSeleccionado = pesoActual;

        TextoPesoActual.Text =
            $"Peso actual: {pesoActual:0.###} K";

        PesoTextBox.Text =
            pesoActual.ToString(
                "0.###",
                CultureInfo.CurrentCulture
            );

        Opened += (_, _) =>
        {
            PesoTextBox.Focus();
            PesoTextBox.SelectAll();
        };
    }

    /// <summary>Flechas: ↑ / → suben 0.1 kg, ↓ / ← bajan 0.1 kg (sin mouse).</summary>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        var paso = e.Key switch
        {
            Key.Up or Key.Right or Key.Add or Key.OemPlus => 0.1m,
            Key.Down or Key.Left or Key.Subtract or Key.OemMinus => -0.1m,
            _ => 0m
        };

        if (paso != 0m)
        {
            var actual = decimal.TryParse(PesoTextBox.Text?.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out var p)
                ? p
                : _pesoActual;

            var nuevo = Math.Round(actual + paso, 3);

            if (nuevo > 0m)
            {
                PesoTextBox.Text = nuevo.ToString("0.###", CultureInfo.CurrentCulture);
                PesoTextBox.CaretIndex = PesoTextBox.Text.Length;
            }

            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }


    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(false);
    }

    private void Aceptar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        var texto =
            PesoTextBox.Text?.Trim();

        if (string.IsNullOrWhiteSpace(texto))
            return;

        if (!decimal.TryParse(
                texto,
                NumberStyles.Number,
                CultureInfo.CurrentCulture,
                out var peso))
        {
            return;
        }

        if (peso <= 0m)
            return;

        PesoSeleccionado = peso;

        Close(true);
    }
}