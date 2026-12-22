using System;
using System.Globalization;

using Avalonia.Controls;
using Avalonia.Interactivity;

using NovaCoreESDM.Services.Turnos;

namespace NovaCoreESDM.Views.Turno;

/// <summary>
/// Obligatoria al terminar el corte: la cajera escribe el fondo con el que
/// empieza el siguiente turno. No se puede cerrar sin guardarlo.
/// </summary>
public partial class FondoSiguienteWindow : Window
{
    private readonly int _idCaja;
    private readonly int _idTurno;
    private readonly string? _cajera;

    private decimal? _monto;
    private bool _guardado;
    private bool _procesando;

    /// <summary>Monto que quedó guardado.</summary>
    public decimal Monto { get; private set; }


    public FondoSiguienteWindow() : this(0, 0, null) { }


    public FondoSiguienteWindow(int idCaja, int idTurno, string? cajera)
    {
        InitializeComponent();

        _idCaja = idCaja;
        _idTurno = idTurno;
        _cajera = cajera;

        Opened += (_, _) => TxtMonto.Focus();

        // Obligatoria: la X y Alt+F4 no la cierran hasta guardar.
        Closing += (_, e) =>
        {
            if (!_guardado)
            {
                e.Cancel = true;
                MostrarMensaje("Escribe el fondo del siguiente turno para terminar.", error: true);
                TxtMonto.Focus();
            }
        };
    }


    private void Monto_TextChanged(object? sender, TextChangedEventArgs e)
    {
        var texto = (TxtMonto.Text ?? string.Empty).Trim().Replace("$", "").Replace(",", "");

        _monto = decimal.TryParse(texto, NumberStyles.Number, CultureInfo.InvariantCulture, out var v) && v >= 0m
            ? Math.Round(v, 2)
            : null;

        BtnGuardar.IsEnabled = _monto.HasValue && !_procesando;

        if (!string.IsNullOrWhiteSpace(texto) && !_monto.HasValue)
            MostrarMensaje("Escribe solo el monto, por ejemplo 1500 o 1500.50.", error: true);
        else
            TxtMensaje.IsVisible = false;
    }


    private void MontoRapido_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string valor })
        {
            TxtMonto.Text = valor;
            TxtMonto.CaretIndex = valor.Length;
            TxtMonto.Focus();
        }
    }


    private async void Guardar_Click(object? sender, RoutedEventArgs e)
    {
        if (_procesando || !_monto.HasValue)
            return;

        _procesando = true;
        BtnGuardar.IsEnabled = false;
        TxtMonto.IsEnabled = false;
        TxtBoton.Text = "Guardando…";

        var enServidor = await new FondoSiguienteService().GuardarAsync(_idCaja, _idTurno, _monto.Value, _cajera);

        Monto = _monto.Value;
        _guardado = true;

        if (!enServidor)
        {
            // Quedó en el equipo: se propone igual en esta caja y se reenvía al abrir turno.
            Console.WriteLine("FONDO SIGUIENTE: guardado en el equipo, pendiente de enviar al servidor.");
        }

        Close(Monto);
    }


    private void MostrarMensaje(string texto, bool error)
    {
        TxtMensaje.Text = texto;
        TxtMensaje.Foreground = Avalonia.Media.Brush.Parse(error ? "#B91C1C" : "#166534");
        TxtMensaje.IsVisible = true;
    }
}
