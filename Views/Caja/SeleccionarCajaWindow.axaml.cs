using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.Configuration;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.ViewModels.Caja;
using NovaCoreESDM.Views.Turno;

using CajaModel = NovaCoreESDM.Models.Caja.Caja;

namespace NovaCoreESDM.Views.Caja;

public partial class SeleccionarCajaWindow : Window
{
    private readonly SeleccionarCajaViewModel _viewModel;

    private readonly TerminalConfigurationService
        _terminalConfigurationService;

    /// <summary>Recarga la lista cada 30 s: cajas nuevas o liberadas sin reiniciar.</summary>
    private readonly DispatcherTimer _temporizadorRecarga =
        new() { Interval = TimeSpan.FromSeconds(30) };

    public SeleccionarCajaWindow()
    {
        AvaloniaXamlLoader.Load(this);

        _viewModel =
            new SeleccionarCajaViewModel();

        _terminalConfigurationService =
            new TerminalConfigurationService();

        DataContext =
            _viewModel;

        _viewModel.CajaConfirmada +=
            OnCajaConfirmada;

        Opened +=
            OnWindowOpened;

        _temporizadorRecarga.Tick +=
            OnTemporizadorRecarga;

        KeyDown +=
            OnTeclaPresionada;

        if (this.FindControl<TextBox>("BusquedaTextBox") is { } busqueda)
        {
            _busqueda = busqueda;
            busqueda.KeyDown += OnTeclaBusqueda;
        }

        // Al cambiar de paso, el cursor vuelve al buscador.
        _viewModel.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SeleccionarCajaViewModel.EnPasoCajas))
                Dispatcher.UIThread.Post(EnfocarBusqueda, DispatcherPriority.Background);
        };
    }

    private TextBox? _busqueda;

    private void EnfocarBusqueda() =>
        _busqueda?.Focus();

    /// <summary>
    /// Enter en el buscador: si solo queda una sucursal, entra a ella; si
    /// solo queda una caja disponible, la marca. Esc en el paso 2 regresa.
    /// </summary>
    private void OnTeclaBusqueda(
        object? sender,
        KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            if (_viewModel.EnPasoUnidades && _viewModel.Unidades.Count == 1)
            {
                _viewModel.UnidadSeleccionada = _viewModel.Unidades[0];
                e.Handled = true;
            }
            else if (_viewModel.EnPasoCajas && _viewModel.CajaSeleccionada is null)
            {
                var disponibles = _viewModel.Cajas.Where(c => !c.EnUso).ToList();

                if (disponibles.Count == 1)
                {
                    _viewModel.CajaSeleccionada = disponibles[0];
                    e.Handled = true;
                }
            }
        }
        else if (e.Key == Key.Escape && _viewModel.PuedeVolver)
        {
            if (!string.IsNullOrEmpty(_viewModel.TextoBusqueda))
                _viewModel.TextoBusqueda = string.Empty;
            else
                _viewModel.VolverAUnidadesCommand.Execute(null);

            e.Handled = true;
        }
    }

    private async void OnTemporizadorRecarga(
        object? sender,
        EventArgs e)
    {
        await _viewModel.ActualizarEnSegundoPlanAsync();
    }

    private async void OnTeclaPresionada(
        object? sender,
        KeyEventArgs e)
    {
        if (e.Key != Key.F5)
            return;

        e.Handled = true;

        await _viewModel.CargarCajasAsync();
    }

    private async void OnWindowOpened(
        object? sender,
        EventArgs e)
    {
        await _viewModel.CargarCajasAsync();

        EnfocarBusqueda();

        _temporizadorRecarga.Start();
    }

    private async void OnCajaConfirmada(
        CajaModel caja)
    {
        _temporizadorRecarga.Stop();

        var configuracion =
            new TerminalConfiguration
            {
                IdCaja = caja.Id,
                UuidCaja = caja.Uuid,

                IdEmpresa =
                    caja.IdEmpresa,

                IdUnidadOperativa =
                    caja.IdUnidadOperativa,

                UnidadCodigo =
                    caja.UnidadCodigo,

                UnidadNombre =
                    caja.UnidadNombre,

                BodegasNombre =
                    caja.BodegasNombre,

                CodigoCaja =
                    caja.Codigo,

                NombreCaja =
                    caja.Nombre,

                NumeroTerminal =
                    caja.NumeroTerminal,

                SerieTicket =
                    caja.SerieTicket,

                SoloVende =
                    caja.SoloVende
            };

        await _terminalConfigurationService
            .GuardarConfiguracionAsync(
                configuracion
            );

        NovaCoreESDM.Models.Session.PosSession.CajaSoloVende =
            caja.SoloVende;

        var aperturaTurnoWindow =
            new AperturaTurnoWindow();

        if (Application.Current?.ApplicationLifetime
            is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = aperturaTurnoWindow;
        }

        aperturaTurnoWindow.Show();
        Close();
    }

    protected override void OnClosed(
        EventArgs e)
    {
        _temporizadorRecarga.Stop();

        _temporizadorRecarga.Tick -=
            OnTemporizadorRecarga;

        KeyDown -=
            OnTeclaPresionada;

        _viewModel.CajaConfirmada -=
            OnCajaConfirmada;

        Opened -=
            OnWindowOpened;

        base.OnClosed(e);
    }
}