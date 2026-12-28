using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using NovaCoreESDM.Models.Ventas;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Pago con una terminal bancaria que no está conectada al punto de venta
/// (externa, o cualquiera cuando no hay internet): el cajero cobra en la
/// terminal y captura aquí la autorización del voucher.
/// </summary>
public partial class PagoTarjetaExternaWindow : Window
{
    private readonly decimal _saldo;

    public decimal Importe { get; private set; }
    public bool EsDebito { get; private set; }
    public string Autorizacion { get; private set; } = string.Empty;
    public string UltimosDigitos { get; private set; } = string.Empty;
    public string NombreCliente { get; private set; } = string.Empty;

    /// <summary>Terminal con la que se cobró (null si la caja no tiene terminales en el catálogo).</summary>
    public TerminalBancariaCaja? Terminal { get; private set; }

    private readonly IReadOnlyList<TerminalBancariaCaja> _terminales;

    // Terminaciones de las tarjetas ya cobradas en esta venta (2 tarjetas):
    // si se escribe la misma, se avisa antes de registrar.
    private readonly IReadOnlyCollection<string> _terminacionesCobradas;
    private string? _terminacionRepetidaConfirmada;


    // Constructor sin parámetros para el diseñador.
    public PagoTarjetaExternaWindow() : this(0m, sinConexion: false) { }


    public PagoTarjetaExternaWindow(
        decimal saldo,
        bool sinConexion,
        IReadOnlyList<TerminalBancariaCaja>? terminales = null,
        IReadOnlyCollection<string>? terminacionesCobradas = null,
        string? nombreCliente = null)
    {
        InitializeComponent();

        // Ya viene el cliente de la venta (alias de mostrador o el elegido).
        if (!string.IsNullOrWhiteSpace(nombreCliente))
            NombreClienteTextBox.Text = nombreCliente.Trim();

        _terminacionesCobradas = terminacionesCobradas ?? Array.Empty<string>();

        _terminales = terminales ?? Array.Empty<TerminalBancariaCaja>();
        PrepararTerminales();

        if (sinConexion)
        {
            TextoEncabezado.Text = "TARJETA · SIN CONEXIÓN";
            TextoInstrucciones.Text =
                "Sin internet el punto de venta no se comunica con la terminal. Cobra directo en la terminal bancaria y, cuando el pago salga aprobado, captura aquí los datos del voucher.";
        }

        _saldo = Math.Round(saldo, 2);

        TextoSaldo.Text = $"${_saldo:N2}";
        ImporteTextBox.Text = _saldo.ToString("0.00", CultureInfo.InvariantCulture);

        Opened += (_, _) =>
            Dispatcher.UIThread.Post(
                () =>
                {
                    AutorizacionTextBox.Focus(NavigationMethod.Tab);
                },
                DispatcherPriority.Input);
    }


    // Una sola terminal: se muestra fija. Varias: se elige (la predeterminada
    // de la caja ya viene marcada). Ninguna: como antes, sin elegir.
    private void PrepararTerminales()
    {
        if (_terminales.Count == 0)
            return;

        PanelTerminal.IsVisible = true;

        if (_terminales.Count == 1)
        {
            Terminal = _terminales[0];
            TerminalCombo.IsVisible = false;
            TarjetaTerminalUnica.IsVisible = true;
            TextoTerminalUnica.Text = _terminales[0].Texto;
            return;
        }

        TerminalCombo.ItemsSource = _terminales;
        TerminalCombo.SelectedItem = _terminales.FirstOrDefault(t => t.EsPredeterminada);
    }


    private void Cancelar_Click(object? sender, RoutedEventArgs e) =>
        Close(false);


    private async void Confirmar_Click(object? sender, RoutedEventArgs e)
    {
        TextoMensaje.Text = string.Empty;

        var textoImporte = (ImporteTextBox.Text ?? string.Empty)
            .Replace("$", string.Empty)
            .Replace(",", string.Empty)
            .Trim();

        if (!decimal.TryParse(textoImporte, NumberStyles.Number, CultureInfo.InvariantCulture, out var importe) ||
            importe <= 0m)
        {
            Error("Escribe el importe que se cobró en la terminal.", ImporteTextBox);
            return;
        }

        importe = Math.Round(importe, 2);

        if (importe > _saldo)
        {
            Error($"El importe no puede ser mayor al saldo (${_saldo:N2}).", ImporteTextBox);
            return;
        }

        var terminal = _terminales.Count switch
        {
            0 => null,
            1 => _terminales[0],
            _ => TerminalCombo.SelectedItem as TerminalBancariaCaja
        };

        if (_terminales.Count > 1 && terminal is null)
        {
            TextoMensaje.Text = "Elige con qué terminal se cobró (la que aparece en el voucher).";
            TerminalCombo.Focus();
            TerminalCombo.IsDropDownOpen = true;
            return;
        }

        var autorizacion = (AutorizacionTextBox.Text ?? string.Empty).Trim().ToUpperInvariant();

        if (autorizacion.Length < 4 || !autorizacion.All(char.IsLetterOrDigit))
        {
            Error("Captura el número de autorización del voucher (mínimo 4 letras o números).", AutorizacionTextBox);
            return;
        }

        var digitos = (DigitosTextBox.Text ?? string.Empty).Trim();

        if (digitos.Length > 0 && (digitos.Length != 4 || !digitos.All(char.IsDigit)))
        {
            Error("Los últimos dígitos deben ser 4 números (o déjalo vacío).", DigitosTextBox);
            return;
        }

        // Segunda tarjeta con la MISMA terminación que la primera: casi
        // siempre es la misma tarjeta pasada dos veces. Se avisa una vez;
        // si de verdad es así, se confirma presionando otra vez.
        if (digitos.Length == 4 &&
            _terminacionesCobradas.Contains(digitos) &&
            _terminacionRepetidaConfirmada != digitos)
        {
            _terminacionRepetidaConfirmada = digitos;
            Error($"La tarjeta ****{digitos} ya se cobró en esta venta. Revisa que sea OTRA tarjeta. " +
                  "Si de verdad es la misma, presiona Confirmar otra vez.", DigitosTextBox);
            return;
        }

        var esDebito = DebitoRadio.IsChecked == true;
        var nombreCliente = (NombreClienteTextBox.Text ?? string.Empty).Trim();

        // Antes de registrar: la cajera revisa tipo, autorización y cliente
        // contra el voucher. «Corregir» regresa a esta ventana con lo capturado.
        var revision = new ConfirmarTarjetaWindow(
            importe, esDebito, autorizacion, nombreCliente, digitos,
            terminal is null ? null : $"{terminal.Nombre} {terminal.Banco}".Trim());

        if (!await revision.ShowDialog<bool>(this))
        {
            AutorizacionTextBox.Focus();
            AutorizacionTextBox.SelectAll();
            return;
        }

        Importe = importe;
        EsDebito = esDebito;
        Autorizacion = autorizacion;
        UltimosDigitos = digitos;
        NombreCliente = nombreCliente;
        Terminal = terminal;

        Close(true);
    }


    private void Error(string mensaje, TextBox campo)
    {
        TextoMensaje.Text = mensaje;
        campo.Focus();
        campo.SelectAll();
    }
}
