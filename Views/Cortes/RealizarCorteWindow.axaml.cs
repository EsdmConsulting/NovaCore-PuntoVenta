using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

using NovaCoreESDM.Models.Turno;
using NovaCoreESDM.Services.Turnos;

namespace NovaCoreESDM.Views.Cortes;

public partial class RealizarCorteWindow : Window
{
    // ============================================================
    // CONTEO DE BILLETES Y MONEDAS
    // ============================================================

    private static readonly decimal[] Billetes = { 1000m, 500m, 200m, 100m, 50m, 20m };
    private static readonly decimal[] Monedas = { 10m, 5m, 2m, 1m, 0.5m };

    private readonly System.Collections.Generic.List<TextBox> _cajasPiezas = new();
    private readonly System.Collections.Generic.List<(decimal Valor, TextBox Caja, TextBlock Importe)> _denominaciones = new();


    /// <summary>Clave de la denominación para el servidor y el ticket ("1000", "0.50").</summary>
    internal static string ClaveDenominacion(decimal valor) =>
        valor < 1m ? valor.ToString("0.00", CultureInfo.InvariantCulture) : valor.ToString("0", CultureInfo.InvariantCulture);


    private void ConstruirDenominaciones()
    {
        GridDenominaciones.Children.Add(ColumnaDenominaciones("BILLETES", Billetes, 0));
        GridDenominaciones.Children.Add(ColumnaDenominaciones("MONEDAS", Monedas, 1));
    }


    private StackPanel ColumnaDenominaciones(string titulo, decimal[] valores, int columna)
    {
        var panel = new StackPanel { Spacing = 6 };
        Grid.SetColumn(panel, columna);

        panel.Children.Add(new TextBlock
        {
            Text = titulo,
            Foreground = Brush.Parse("#64748B"),
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            LetterSpacing = 1.2
        });

        foreach (var valor in valores)
        {
            var fila = new Grid { ColumnDefinitions = new ColumnDefinitions("62,64,*"), ColumnSpacing = 8 };

            var etiqueta = new TextBlock
            {
                Text = valor < 1m ? $"${valor:0.00}" : $"${valor:N0}",
                FontSize = 15,
                FontWeight = FontWeight.Bold,
                Foreground = Brush.Parse(valor >= 20m ? "#166534" : "#92400E"),
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };

            var caja = new TextBox
            {
                Height = 34,
                MinHeight = 34,
                FontSize = 15,
                FontWeight = FontWeight.SemiBold,
                Padding = new Avalonia.Thickness(6, 0),
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
                PlaceholderText = "0",
                MaxLength = 5,
                CornerRadius = new Avalonia.CornerRadius(8)
            };
            Grid.SetColumn(caja, 1);

            var importe = new TextBlock
            {
                Text = "$0.00",
                FontSize = 13,
                Foreground = Brush.Parse("#64748B"),
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
            };
            Grid.SetColumn(importe, 2);

            var indice = _cajasPiezas.Count;
            caja.TextChanged += (_, _) => RecalcularConteo();
            caja.GotFocus += (_, _) => caja.SelectAll();
            caja.AddHandler(KeyDownEvent, (_, e) => TeclaDenominacion(e, indice),
                Avalonia.Interactivity.RoutingStrategies.Tunnel);

            fila.Children.Add(etiqueta);
            fila.Children.Add(caja);
            fila.Children.Add(importe);
            panel.Children.Add(fila);

            _cajasPiezas.Add(caja);
            _denominaciones.Add((valor, caja, importe));
        }

        return panel;
    }


    /// <summary>Enter / ↓ siguiente, ↑ anterior; solo números.</summary>
    private void TeclaDenominacion(Avalonia.Input.KeyEventArgs e, int indice)
    {
        switch (e.Key)
        {
            case Avalonia.Input.Key.Enter:
            case Avalonia.Input.Key.Down:
                e.Handled = true;
                if (indice + 1 < _cajasPiezas.Count)
                    _cajasPiezas[indice + 1].Focus();
                else
                    TxtObservaciones.Focus();
                return;

            case Avalonia.Input.Key.Up:
                e.Handled = true;
                if (indice > 0)
                    _cajasPiezas[indice - 1].Focus();
                return;
        }

        // Letras, signos o punto: no se aceptan (son piezas enteras).
        var esNumero = e.Key is >= Avalonia.Input.Key.D0 and <= Avalonia.Input.Key.D9
                       or >= Avalonia.Input.Key.NumPad0 and <= Avalonia.Input.Key.NumPad9;
        var esEdicion = e.Key is Avalonia.Input.Key.Back or Avalonia.Input.Key.Delete
                        or Avalonia.Input.Key.Left or Avalonia.Input.Key.Right
                        or Avalonia.Input.Key.Tab or Avalonia.Input.Key.Escape
                        or Avalonia.Input.Key.Home or Avalonia.Input.Key.End;

        if (!esNumero && !esEdicion && e.KeyModifiers == Avalonia.Input.KeyModifiers.None)
            e.Handled = true;
    }


    private void RecalcularConteo()
    {
        var total = 0m;
        var algo = false;

        foreach (var (valor, caja, importe) in _denominaciones)
        {
            var piezas = LeerPiezas(caja);
            var subtotal = valor * piezas;
            importe.Text = $"${subtotal:N2}";
            importe.Foreground = Brush.Parse(piezas > 0 ? "#0B1220" : "#94A3B8");
            total += subtotal;
            algo |= !string.IsNullOrWhiteSpace(caja.Text);
        }

        // El total contado se calcula; el resto de la pantalla sigue igual.
        // Se usa el total directo (no se vuelve a leer del texto).
        _efectivoContado = algo ? total : 0m;
        _tieneEfectivoCapturado = algo;
        TxtEfectivoContado.Text = algo ? total.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty;
        ActualizarDiferencia();
    }


    private static int LeerPiezas(TextBox caja) =>
        int.TryParse((caja.Text ?? string.Empty).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n > 0 ? n : 0;


    /// <summary>Denominación → piezas (solo las que tienen piezas).</summary>
    private System.Collections.Generic.Dictionary<string, int> DesgloseContado()
    {
        var desglose = new System.Collections.Generic.Dictionary<string, int>();

        foreach (var (valor, caja, _) in _denominaciones)
        {
            var piezas = LeerPiezas(caja);
            if (piezas > 0)
                desglose[ClaveDenominacion(valor)] = piezas;
        }

        return desglose;
    }


    private async Task ImprimirTicketCorteAsync(int idTurno, CerrarTurnoResponse resultado)
    {
        try
        {
            // El resumen ya cerrado (con el corte); si no llega, el de antes de cerrar.
            var resumen = _resumen;
            try
            {
                var r = await _turnosService.ObtenerResumenTurnoAsync(idTurno);
                if (r.Res == 1 && r.Data is not null)
                    resumen = r.Data;
            }
            catch { }

            var turno = resumen.Turno;
            var datosCierre = resultado.Data?.Resumen;

            await new NovaCoreESDM.Services.Printing.TicketVentaService().ImprimirCorteAsync(
                new NovaCoreESDM.Services.Printing.TicketVentaService.DatosCorte
                {
                    IdCorte = resultado.Data?.IdCorte ?? 0,
                    IdTurno = idTurno,
                    Caja = turno?.CajaCodigo ?? NovaCoreESDM.Models.Session.PosSession.CodigoCaja,
                    Cajero = NovaCoreESDM.Models.Session.PosSession.NombreUsuario,
                    Apertura = FechaCorta(turno?.FechaApertura),
                    Cierre = string.IsNullOrWhiteSpace(turno?.FechaCierre) ? DateTime.Now.ToString("dd/MM/yyyy HH:mm") : FechaCorta(turno?.FechaCierre),
                    EfectivoEsperado = datosCierre?.EfectivoSistema.HasValue == true ? datosCierre.EfectivoSistema.Value : _efectivoEsperado,
                    EfectivoContado = _efectivoContado,
                    Desglose = DesgloseContado(),
                    Observaciones = string.IsNullOrWhiteSpace(TxtObservaciones.Text) ? null : TxtObservaciones.Text.Trim(),
                    Resumen = resumen
                });
        }
        catch (Exception ex)
        {
            Console.WriteLine($"CORTE REALIZADO, PERO NO SE IMPRIMIÓ EL TICKET: {ex.Message}");
        }
    }


    internal static string FechaCorta(string? fecha) =>
        DateTime.TryParse(fecha, CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
            ? f.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)
            : fecha ?? string.Empty;


    private readonly TurnosService
        _turnosService;

    private ResumenTurnoData
        _resumen;

    private decimal
        _efectivoEsperado;

    private decimal
        _efectivoContado;

    private bool
        _tieneEfectivoCapturado;

    private bool
        _procesando;

    /// <summary>La ventana se cierra sola al terminar el corte (la X no).</summary>
    private bool
        _cierreConfirmado;


    // ============================================================
    // RESULTADO
    // ============================================================

    public bool CorteRealizadoCorrectamente
    {
        get;
        private set;
    }


    public CerrarTurnoResponse? ResultadoCierre
    {
        get;
        private set;
    }


    // ============================================================
    // ACCIÓN DESPUÉS DEL CORTE
    // ============================================================

    public AccionDespuesCorte AccionPosterior
    {
        get;
        private set;
    } = AccionDespuesCorte.Ninguna;


    // ============================================================
    // CONSTRUCTOR
    // ============================================================

    public RealizarCorteWindow(
        ResumenTurnoData resumen)
    {
        InitializeComponent();

        _turnosService =
            new TurnosService();

        _resumen =
            resumen;

        CargarResumen();


        ConstruirDenominaciones();

        // El cursor arranca en los billetes de $1,000.
        Opened +=
            (_, _) =>
            {
                _cajasPiezas[0].Focus();
                _cajasPiezas[0].SelectAll();
            };

        // Mientras se cierra el turno (o se imprime / captura el fondo
        // siguiente) no se puede cerrar con la X: quedaría la caja con un
        // turno ya cerrado en el servidor y la sesión sin limpiar.
        Closing +=
            (_, e) =>
            {
                if (_procesando && !_cierreConfirmado)
                    e.Cancel = true;
            };
    }


    // ============================================================
    // CARGAR INFORMACIÓN
    // ============================================================

    private void CargarResumen()
    {
        var turno =
            _resumen.Turno;

        var ventas =
            _resumen.Ventas;

        var abonos =
            _resumen.AbonosCredito;

        var caja =
            _resumen.Caja;


        if (turno is null ||
            caja is null)
        {
            MostrarError(
                "No fue posible obtener la información del turno.");

            BtnConfirmar.IsEnabled =
                false;

            return;
        }


        _efectivoEsperado =
            caja.EfectivoEsperado;


        // ========================================================
        // INFORMACIÓN DEL TURNO
        // ========================================================

        var nombreCaja =
            !string.IsNullOrWhiteSpace(
                turno.CajaNombre)
                ? turno.CajaNombre
                : "Caja";


        TxtInformacionTurno.Text =
            $"{nombreCaja} · Turno #{turno.Id}";


        // ========================================================
        // EFECTIVO
        // ========================================================

        var abonosEfectivo =
            abonos?.Efectivo ?? 0m;


        /*
         * IMPORTANTE:
         *
         * caja.Ingresos incluye los abonos de crédito
         * realizados en efectivo.
         *
         * Como visualmente los mostramos por separado,
         * "Otros ingresos" debe excluir esos abonos.
         */

        var otrosIngresos =
            Math.Max(
                0m,
                caja.Ingresos -
                abonosEfectivo);


        TxtFondoInicial.Text =
            FormatearMoneda(
                caja.FondoInicial);


        TxtVentasEfectivo.Text =
            FormatearMoneda(
                ventas?.Efectivo ?? 0m);


        TxtAbonosCreditoEfectivo.Text =
            FormatearMoneda(
                abonosEfectivo);


        TxtOtrosIngresos.Text =
            FormatearMoneda(
                otrosIngresos);


        TxtRetiros.Text =
            FormatearSalida(
                caja.Retiros);


        TxtEgresos.Text =
            FormatearSalida(
                caja.Egresos);


        TxtDevoluciones.Text =
            FormatearSalida(
                caja.Devoluciones);


        TxtEfectivoEsperado.Text =
            FormatearMoneda(
                _efectivoEsperado);


        ActualizarDiferencia();
    }


    // ============================================================
    // EFECTIVO CONTADO
    // ============================================================

    private void EfectivoContado_TextChanged(
        object? sender,
        TextChangedEventArgs e)
    {
        var texto =
            TxtEfectivoContado.Text?
                .Trim();


        if (string.IsNullOrWhiteSpace(
                texto))
        {
            _tieneEfectivoCapturado =
                false;

            _efectivoContado =
                0m;

            ActualizarDiferencia();

            return;
        }


        if (TryParseDecimal(
                texto,
                out var valor) &&
            valor >= 0m)
        {
            _efectivoContado =
                valor;

            _tieneEfectivoCapturado =
                true;

            OcultarError();
        }
        else
        {
            _efectivoContado =
                0m;

            _tieneEfectivoCapturado =
                false;
        }


        ActualizarDiferencia();
    }


    // ============================================================
    // ACTUALIZAR DIFERENCIA
    // ============================================================

    private void ActualizarDiferencia()
    {
        if (!_tieneEfectivoCapturado)
        {
            TxtDiferencia.Text =
                "$0.00";

            TxtEstadoDiferencia.Text =
                "PENDIENTE";

            TxtEstadoDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#64748B"));

            TxtDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#334155"));

            BorderDiferencia.Background =
                new SolidColorBrush(
                    Color.Parse("#F8FAFC"));

            BorderDiferencia.BorderBrush =
                new SolidColorBrush(
                    Color.Parse("#CBD5E1"));

            BtnConfirmar.IsEnabled =
                false;

            return;
        }


        var diferencia =
            _efectivoContado -
            _efectivoEsperado;


        TxtDiferencia.Text =
            FormatearDiferencia(
                diferencia);


        // ========================================================
        // CUADRADO
        // ========================================================

        if (diferencia == 0m)
        {
            TxtEstadoDiferencia.Text =
                "CUADRADO";

            TxtEstadoDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#15803D"));

            TxtDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#15803D"));

            BorderDiferencia.Background =
                new SolidColorBrush(
                    Color.Parse("#F0FDF4"));

            BorderDiferencia.BorderBrush =
                new SolidColorBrush(
                    Color.Parse("#BBF7D0"));
        }

        // ========================================================
        // SOBRANTE
        // ========================================================

        else if (diferencia > 0m)
        {
            TxtEstadoDiferencia.Text =
                "SOBRANTE";

            TxtEstadoDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#B45309"));

            TxtDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#B45309"));

            BorderDiferencia.Background =
                new SolidColorBrush(
                    Color.Parse("#FFFBEB"));

            BorderDiferencia.BorderBrush =
                new SolidColorBrush(
                    Color.Parse("#FDE68A"));
        }

        // ========================================================
        // FALTANTE
        // ========================================================

        else
        {
            TxtEstadoDiferencia.Text =
                "FALTANTE";

            TxtEstadoDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#C61F2B"));

            TxtDiferencia.Foreground =
                new SolidColorBrush(
                    Color.Parse("#C61F2B"));

            BorderDiferencia.Background =
                new SolidColorBrush(
                    Color.Parse("#FEF2F2"));

            BorderDiferencia.BorderBrush =
                new SolidColorBrush(
                    Color.Parse("#FECACA"));
        }


        BtnConfirmar.IsEnabled =
            !_procesando;
    }


    // ============================================================
    // CONFIRMAR
    // ============================================================

    private async void Confirmar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (_procesando)
        {
            return;
        }


        if (!_tieneEfectivoCapturado)
        {
            MostrarError(
                "Ingresa el efectivo contado físicamente.");

            return;
        }


        var turno =
            _resumen.Turno;


        if (turno is null ||
            turno.Id <= 0)
        {
            MostrarError(
                "No se encontró un turno válido.");

            return;
        }


        // Las ventas hechas sin internet deben llegar al servidor antes
        // del corte; si no, el corte saldría sin ellas.
        var ventasSinEnviar =
            NovaCoreESDM.Services.Offline.VentasPendientesService
                .ContarPorEnviar(turno.Id)
            + NovaCoreESDM.Services.Offline.AbonosPendientesService
                .ContarPorEnviar(turno.Id);

        if (ventasSinEnviar > 0)
        {
            if (NovaCoreESDM.Services.Offline.ConexionService.EstaEnLinea)
                _ = Task.Run(NovaCoreESDM.Services.Offline.VentasPendientesService
                    .EnviarPendientesAsync);

            MostrarError(
                $"Hay {ventasSinEnviar} venta(s) o abono(s) hechos sin conexión que todavía no llegan al servidor. " +
                "Se envían solas cuando hay internet; espera unos segundos y vuelve a intentar el corte.");

            return;
        }


        // Las rechazadas por el servidor tampoco están en el corte: no se
        // cierra el turno sin ellas (se reintentan desde Cortes al iniciar).
        var rechazadas =
            NovaCoreESDM.Services.Offline.VentasPendientesService
                .ContarRechazadas(turno.Id)
            + NovaCoreESDM.Services.Offline.AbonosPendientesService
                .ContarRechazados(turno.Id);

        if (rechazadas > 0)
        {
            MostrarError(
                $"El servidor rechazó {rechazadas} venta(s) o abono(s) hechos sin conexión en este turno; " +
                "el corte no se puede cerrar sin ellos. Cierra esta ventana, inicia el corte de nuevo y elige " +
                "«Reintentar envío». Si sigue rechazado, avisa a tu supervisor.\n" +
                NovaCoreESDM.Services.Offline.VentasPendientesService.DescribirRechazados(turno.Id));

            return;
        }


        // El efectivo esperado se tomó al abrir la ventana; mientras se
        // contaba pudieron llegar ventas sin conexión, retiros, etc. Se
        // vuelve a consultar justo antes de confirmar.
        BtnConfirmar.IsEnabled =
            false;

        try
        {
            var actualizado =
                await _turnosService
                    .ObtenerResumenTurnoAsync(
                        turno.Id);

            if (actualizado.Res != 1 ||
                actualizado.Data?.Turno is null ||
                actualizado.Data.Caja is null)
            {
                MostrarError(
                    "No se pudo actualizar el efectivo esperado del turno: " +
                    (actualizado.Msg ?? "sin respuesta del servidor.") +
                    " Revisa la conexión y vuelve a intentar.");

                return;
            }

            var esperadoAnterior =
                _efectivoEsperado;

            _resumen =
                actualizado.Data;

            CargarResumen();

            if (_efectivoEsperado != esperadoAnterior)
                MostrarError(
                    $"El efectivo esperado se actualizó de {FormatearMoneda(esperadoAnterior)} " +
                    $"a {FormatearMoneda(_efectivoEsperado)} (llegaron movimientos mientras contabas).");
        }
        finally
        {
            ActualizarDiferencia();
        }


        var confirmar =
            new ConfirmarCierreCorteWindow(
                _efectivoEsperado,
                _efectivoContado);


        var confirmado =
            await confirmar
                .ShowDialog<bool>(
                    this);


        if (!confirmado)
        {
            return;
        }


        await EjecutarCierreAsync(
            turno.Id);
    }


    // ============================================================
    // EJECUTAR CIERRE
    // ============================================================

    private async Task EjecutarCierreAsync(
        int idTurno)
    {
        try
        {
            _procesando =
                true;

            BtnConfirmar.IsEnabled =
                false;

            BtnCancelar.IsEnabled =
                false;

            TxtEfectivoContado.IsEnabled =
                false;

            foreach (var caja in _cajasPiezas)
                caja.IsEnabled = false;

            TxtObservaciones.IsEnabled =
                false;

            OcultarError();


            var request =
                new CerrarTurnoRequest
                {
                    IdTurno =
                        idTurno,

                    EfectivoDeclarado =
                        _efectivoContado,

                    DesgloseEfectivo =
                        DesgloseContado() is { Count: > 0 } conteo ? conteo : null,

                    Observaciones =
                        string.IsNullOrWhiteSpace(
                            TxtObservaciones.Text)
                            ? null
                            : TxtObservaciones.Text.Trim()
                };


            var resultado =
                await _turnosService
                    .CerrarTurnoAsync(
                        request);


            // Falló o se agotó el tiempo: el servidor pudo haber cerrado el
            // turno de todos modos. Si ya está CERRADO, el corte se hizo.
            if (resultado.Res != 1)
            {
                var yaCerrado =
                    await ConsultarCierreEnServidorAsync(
                        idTurno);

                if (yaCerrado is null)
                {
                    MostrarError(
                        (resultado.Msg ??
                         "No fue posible realizar el corte.") +
                        " Si el problema fue la conexión, vuelve a confirmar: " +
                        "si el turno ya se cerró se continuará normalmente.");

                    return;
                }

                resultado =
                    yaCerrado;
            }


            CorteRealizadoCorrectamente =
                true;

            ResultadoCierre =
                resultado;


            // Ticket de corte: se imprime solo; si falla, el corte ya quedó
            // y se reimprime desde el historial de cortes.
            await ImprimirTicketCorteAsync(idTurno, resultado);


            // Obligatorio antes de cerrar sesión o abrir otro turno: el fondo
            // con el que empieza el siguiente turno (historial de fondos).
            var idCaja = _resumen.Turno?.IdCaja ?? 0;
            if (idCaja <= 0)
                idCaja = (await new NovaCoreESDM.Services.Configuration.TerminalConfigurationService()
                    .ObtenerConfiguracionAsync())?.IdCaja ?? 0;

            await new NovaCoreESDM.Views.Turno.FondoSiguienteWindow(
                    idCaja,
                    idTurno,
                    NovaCoreESDM.Models.Session.PosSession.NombreUsuario)
                .ShowDialog<decimal>(this);


            // ========================================================
            // MOSTRAR RESULTADO FINAL
            // ========================================================

            var ventanaResultado =
                new CorteRealizadoWindow(
                    resultado);


            var accion =
                await ventanaResultado
                    .ShowDialog<AccionDespuesCorte>(
                        this);


            // ========================================================
            // GUARDAR ACCIÓN ELEGIDA
            // ========================================================

            AccionPosterior =
                accion;


            // ========================================================
            // CERRAR VENTANA DE CORTE
            // ========================================================

            _cierreConfirmado =
                true;

            Close(
                true);
        }
        catch (Exception ex)
        {
            MostrarError(
                $"No fue posible realizar el corte: {ex.Message}");

            // Si el turno ya quedó cerrado, la ventana se puede cerrar y
            // Cortes limpia la sesión (CorteRealizadoCorrectamente).
            if (CorteRealizadoCorrectamente)
            {
                _cierreConfirmado =
                    true;

                BtnCancelar.IsEnabled =
                    true;
            }
        }
        finally
        {
            _procesando =
                false;


            if (!CorteRealizadoCorrectamente)
            {
                BtnCancelar.IsEnabled =
                    true;

                TxtEfectivoContado.IsEnabled =
                    true;

                foreach (var caja in _cajasPiezas)
                    caja.IsEnabled = true;

                TxtObservaciones.IsEnabled =
                    true;

                ActualizarDiferencia();
            }
        }
    }


    // ============================================================
    // CONSULTAR SI EL TURNO YA SE CERRÓ
    // ============================================================
    //
    // Después de un error o un tiempo agotado al cerrar. Regresa una
    // respuesta de cierre armada con el corte del servidor si el turno ya
    // está CERRADO, o null si sigue abierto o no se pudo saber.
    // ============================================================

    private async Task<CerrarTurnoResponse?> ConsultarCierreEnServidorAsync(
        int idTurno)
    {
        for (var intento = 0; intento < 3; intento++)
        {
            if (intento > 0)
                await Task.Delay(2000);

            try
            {
                var estado =
                    await _turnosService
                        .ObtenerResumenTurnoAsync(
                            idTurno);

                if (estado.Res != 1 ||
                    estado.Data?.Turno is null)
                {
                    continue;
                }

                if (!string.Equals(
                        estado.Data.Turno.Estado,
                        "CERRADO",
                        StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var respuesta =
                    new CerrarTurnoResponse
                    {
                        Res = 1,
                        Msg = "El turno ya estaba cerrado en el servidor.",
                        Data = new CerrarTurnoData
                        {
                            IdTurno = idTurno,
                            Estado = "CERRADO"
                        }
                    };

                // Datos del corte (folio, esperado, diferencia), si llegan.
                try
                {
                    var cortes =
                        await new NovaCoreESDM.Services.Cortes.CortesService()
                            .ObtenerCortesAsync(
                                idTurno: idTurno,
                                limit: 1);

                    if (cortes.Res == 1 &&
                        cortes.Data?.Cortes.FirstOrDefault(c => c.IdTurno == idTurno) is { } corte)
                    {
                        respuesta.Data.IdCorte =
                            corte.Id;

                        respuesta.Data.Resumen =
                            new CerrarTurnoResumen
                            {
                                EfectivoSistema = corte.EfectivoEsperado,
                                EfectivoDeclarado = corte.EfectivoDeclarado,
                                Diferencia = corte.Diferencia,
                                TotalVentas = corte.TotalVentas
                            };
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Turno cerrado, pero no se obtuvo el corte: {ex.Message}");
                }

                return respuesta;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"No se pudo consultar el estado del turno {idTurno}: {ex.Message}");
            }
        }

        return null;
    }


    // ============================================================
    // CANCELAR
    // ============================================================

    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (_procesando)
        {
            return;
        }


        Close(
            false);
    }


    // ============================================================
    // MENSAJES
    // ============================================================

    private void MostrarError(
        string mensaje)
    {
        TxtMensaje.Text =
            mensaje;

        TxtMensaje.IsVisible =
            true;
    }


    private void OcultarError()
    {
        TxtMensaje.Text =
            string.Empty;

        TxtMensaje.IsVisible =
            false;
    }


    // ============================================================
    // PARSE DECIMAL
    // ============================================================

    private static bool TryParseDecimal(
        string texto,
        out decimal valor)
    {
        /*
         * El total contado lo escribe RecalcularConteo con
         * InvariantCulture (1250.50): se lee igual. Con la cultura
         * del equipo, en es-ES el punto es separador de miles.
         */

        if (decimal.TryParse(
                texto,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out valor))
        {
            return true;
        }


        valor =
            0m;

        return false;
    }


    // ============================================================
    // FORMATO MONEDA
    // ============================================================

    private static string FormatearMoneda(
        decimal valor)
    {
        return
            $"${valor:N2}";
    }


    private static string FormatearSalida(
        decimal valor)
    {
        return
            $"-${Math.Abs(valor):N2}";
    }


    private static string FormatearDiferencia(
        decimal valor)
    {
        if (valor > 0m)
        {
            return
                $"+${valor:N2}";
        }


        if (valor < 0m)
        {
            return
                $"-${Math.Abs(valor):N2}";
        }


        return
            "$0.00";
    }
}