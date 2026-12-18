using System;
using System.Globalization;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Controls;


namespace NovaCoreESDM.Views.Saldos;

/// <summary>
/// Devuelve en efectivo parte o todo el saldo del cliente. La ventana
/// se queda abierta si el servidor rechaza (contraseña mala, monto mayor…)
/// para corregir sin volver a escribir todo.
/// </summary>
public partial class DevolverSaldoWindow : Window
{
    private readonly decimal _saldo;
    private readonly Func<decimal, string, string, string, Task<string?>>? _registrar;

    private readonly TextBox _monto;
    private readonly TextBox _motivo;
    private readonly TextBox _password;
    private readonly SelectorSupervisor _supervisor;
    private readonly TextBlock _error;
    private readonly Border _errorBorde;
    private bool _trabajando;


    public DevolverSaldoWindow() : this(string.Empty, 0m, null) { }


    public DevolverSaldoWindow(string cliente, decimal saldo, Func<decimal, string, string, string, Task<string?>>? registrar)
    {
        AvaloniaXamlLoader.Load(this);

        _saldo = saldo;
        _registrar = registrar;

        _monto = this.FindControl<TextBox>("MontoTextBox")!;
        _motivo = this.FindControl<TextBox>("MotivoTextBox")!;
        _password = this.FindControl<TextBox>("PasswordTextBox")!;
        _supervisor = this.FindControl<SelectorSupervisor>("Supervisor")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;
        _errorBorde = this.FindControl<Border>("ErrorBorder")!;

        this.FindControl<TextBlock>("ClienteTextBlock")!.Text = cliente;
        this.FindControl<TextBlock>("SaldoTextBlock")!.Text = $"Tiene ${saldo:N2} de saldo";

        _monto.Text = saldo.ToString("N2", CultureInfo.InvariantCulture);
        _password.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; await DevolverAsync(); }
        };

        Opened += (_, _) => Dispatcher.UIThread.Post(() => { _monto.Focus(); _monto.SelectAll(); });
    }


    protected override async void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F10)
        {
            e.Handled = true;
            await DevolverAsync();
            return;
        }

        base.OnKeyDown(e);
    }


    private void Todo_Click(object? sender, RoutedEventArgs e) =>
        _monto.Text = _saldo.ToString("N2", CultureInfo.InvariantCulture);

    private void Cancelar_Click(object? sender, RoutedEventArgs e)
    {
        if (!_trabajando) Close(false);
    }

    private async void Devolver_Click(object? sender, RoutedEventArgs e) => await DevolverAsync();


    private async Task DevolverAsync()
    {
        if (_trabajando || _registrar is null)
            return;

        var limpio = (_monto.Text ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        if (!decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var monto) || monto <= 0)
        {
            Error("Escribe el monto a devolver.", _monto);
            return;
        }

        monto = Math.Round(monto, 2);
        if (monto > _saldo)
        {
            Error($"No puede pasar del saldo del cliente (${_saldo:N2}).", _monto);
            return;
        }

        var motivo = (_motivo.Text ?? string.Empty).Trim();
        if (motivo.Length < 5)
        {
            Error("Escribe el motivo de la devolución (mínimo 5 letras).", _motivo);
            return;
        }

        var usuario = (_supervisor.Usuario ?? string.Empty).Trim();
        var password = _password.Text ?? string.Empty;
        if (usuario.Length == 0 || password.Length == 0)
        {
            Error("El supervisor debe escribir su usuario y contraseña.", usuario.Length == 0 ? _supervisor : _password);
            return;
        }

        Trabajando(true);
        var error = await _registrar(monto, motivo, usuario, password);
        Trabajando(false);

        if (error is not null)
        {
            _password.Text = string.Empty;
            Error(error, _password);
            return;
        }

        // El ViewModel ya tiene la devolución registrada.
        Close(true);
    }


    private void Trabajando(bool si)
    {
        _trabajando = si;
        this.FindControl<ProgressBar>("Avance")!.IsVisible = si;
        this.FindControl<Button>("DevolverButton")!.IsEnabled = !si;
        this.FindControl<Button>("CancelarButton")!.IsEnabled = !si;
        if (si) _errorBorde.IsVisible = false;
    }


    private void Error(string texto, Control foco)
    {
        _error.Text = texto;
        _errorBorde.IsVisible = true;
        foco.Focus();
    }
}
