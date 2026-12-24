using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Retiros;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Retiros;

namespace NovaCoreESDM.ViewModels.Retiros;

/// <summary>
/// Retiro parcial de efectivo (F4): monto (directo o contando billetes),
/// observaciones y usuario/contraseña del supervisor. No toca la venta en
/// curso: al terminar el cajero sigue cobrando.
/// </summary>
public partial class RetiroEfectivoViewModel : ViewModelBase
{
    private readonly RetirosService _servicio = new();
    private string _uuid = Guid.NewGuid().ToString();
    private bool _sincronizando;

    /// <summary>
    /// Retiro enviado cuyo resultado no llegó (timeout o se cayó la conexión): el servidor pudo guardarlo. Se conserva
    /// aunque el cajero salga de la pantalla; al volver se repone el mismo monto con el mismo uuid_operacion, así F10
    /// no lo duplica (el servidor contesta idempotente) y se imprimen los vales en cuanto confirma.
    /// </summary>
    private sealed record RetiroPendiente(string Uuid, int IdTurno, decimal Monto, string Observaciones);

    private RetiroPendiente? _pendiente;

    public Func<RetiroRegistrado, Task<bool>>? Imprimir { get; set; }

    /// <summary>MainViewModel regresa a Nueva venta (la venta en curso sigue ahí).</summary>
    public Action? VolverAVender { get; set; }

    public Action? EnfocarMonto { get; set; }

    public ObservableCollection<Denominacion> Billetes { get; } =
        new(new[] { 1000, 500, 200, 100, 50 }.Select(v => new Denominacion(v)));


    [ObservableProperty]
    private decimal? disponible;

    [ObservableProperty]
    private string textoDisponible = "Consultando efectivo en gaveta…";

    [ObservableProperty]
    private string textoMonto = string.Empty;

    [ObservableProperty]
    private bool mostrarCalculadora;

    [ObservableProperty]
    private string observaciones = string.Empty;

    [ObservableProperty]
    private string supervisorUsuario = string.Empty;

    [ObservableProperty]
    private string supervisorPassword = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeConfirmar))]
    private bool estaCargando;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayResultado), nameof(SinResultado), nameof(PuedeConfirmar))]
    private RetiroRegistrado? resultado;

    [ObservableProperty]
    private string textoResultado = string.Empty;

    public bool HayResultado => Resultado is not null;
    public bool SinResultado => Resultado is null;

    public decimal Monto => LeerMonto(TextoMonto) ?? 0m;

    public string TextoTotalBilletes => $"Total contado: ${Billetes.Sum(b => b.Subtotal):N2}";

    public bool PuedeConfirmar => !EstaCargando && Resultado is null && (ReintentaPendiente || !(Disponible is { } max && Monto > max));

    /// <summary>
    /// Se reintenta el retiro sin confirmar (mismo uuid y monto). Si el servidor ya lo guardó, el disponible ya
    /// viene descontado: no se aplica el tope (el servidor contesta idempotente o valida el monto).
    /// </summary>
    private bool ReintentaPendiente =>
        _pendiente is not null &&
        _pendiente.IdTurno == PosSession.IdTurno &&
        _uuid == _pendiente.Uuid &&
        Monto == _pendiente.Monto;


    public RetiroEfectivoViewModel()
    {
        foreach (var billete in Billetes)
            billete.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(Denominacion.Cantidad))
                    SumarBilletes();
            };
    }


    /// <summary>Al entrar a la pantalla: formulario limpio y efectivo actualizado.</summary>
    public async Task IniciarAsync()
    {
        Resultado = null;
        TextoResultado = string.Empty;
        MensajeError = string.Empty;
        Observaciones = string.Empty;
        SupervisorUsuario = string.Empty;
        SupervisorPassword = string.Empty;
        MostrarCalculadora = false;
        _sincronizando = true;
        foreach (var b in Billetes) b.Cantidad = string.Empty;
        _sincronizando = false;
        TextoMonto = string.Empty;
        Disponible = null;
        TextoDisponible = "Consultando efectivo en gaveta…";
        ReponerPendiente();
        LimpiarReimpresion();
        EnfocarMonto?.Invoke();
        await CargarDisponibleAsync();
        await CargarRetirosTurnoAsync();
    }


    /// <summary>Si quedó un retiro sin confirmar en este turno, vuelve a poner su monto con el mismo uuid.</summary>
    private void ReponerPendiente()
    {
        if (_pendiente is null)
            return;

        if (!PosSession.TieneTurnoActivo || _pendiente.IdTurno != PosSession.IdTurno)
        {
            _pendiente = null;
            return;
        }

        TextoMonto = _pendiente.Monto.ToString("0.00", CultureInfo.InvariantCulture);
        Observaciones = _pendiente.Observaciones;
        _uuid = _pendiente.Uuid;
        MensajeError = $"El retiro de ${_pendiente.Monto:N2} no se confirmó (el servidor no respondió). " +
                       "Escribe el supervisor y su contraseña y presiona F10: si ya quedó registrado no se duplica, solo se imprimen los vales.";
    }


    [RelayCommand]
    private void SeguirVendiendo() => VolverAVender?.Invoke();


    public async Task CargarDisponibleAsync()
    {
        if (!PosSession.TieneTurnoActivo)
        {
            TextoDisponible = "Sin turno abierto";
            MensajeError = "Abre turno para hacer retiros de efectivo.";
            return;
        }

        var respuesta = await _servicio.DisponibleAsync(PosSession.IdTurno);

        if (!respuesta.Ok || respuesta.Data is null)
        {
            TextoDisponible = "No se pudo consultar";
            MensajeError = respuesta.Msg ?? "No fue posible consultar el efectivo de la gaveta.";
            return;
        }

        Disponible = respuesta.Data.Disponible;
        TextoDisponible = $"${respuesta.Data.Disponible:N2}";
    }


    partial void OnDisponibleChanged(decimal? value)
    {
        OnPropertyChanged(nameof(PuedeConfirmar));

        if (!ReintentaPendiente && value is { } max && Monto > max)
            MensajeError = $"No puedes retirar más de lo que hay en gaveta. Máximo: ${max:N2}.";
    }


    partial void OnTextoMontoChanged(string value)
    {
        // Mismo monto que el retiro sin confirmar: se conserva su uuid para no duplicarlo.
        _uuid = _pendiente is not null && _pendiente.IdTurno == PosSession.IdTurno && LeerMonto(value) == _pendiente.Monto
            ? _pendiente.Uuid
            : Guid.NewGuid().ToString();
        OnPropertyChanged(nameof(Monto));

        if (!_sincronizando && Billetes.Any(b => b.Piezas > 0))
        {
            // Escribió el monto a mano: la calculadora ya no manda.
            _sincronizando = true;
            foreach (var b in Billetes) b.Cantidad = string.Empty;
            _sincronizando = false;
            OnPropertyChanged(nameof(TextoTotalBilletes));
        }

        ValidarMonto();
    }


    private void SumarBilletes()
    {
        OnPropertyChanged(nameof(TextoTotalBilletes));

        if (_sincronizando)
            return;

        _sincronizando = true;
        var total = Billetes.Sum(b => b.Subtotal);
        TextoMonto = total > 0 ? total.ToString("0.00", CultureInfo.InvariantCulture) : string.Empty;
        _sincronizando = false;
    }


    [RelayCommand]
    private void AlternarCalculadora() => MostrarCalculadora = !MostrarCalculadora;


    private void ValidarMonto()
    {
        OnPropertyChanged(nameof(PuedeConfirmar));
        MensajeError = !ReintentaPendiente && Disponible is { } max && Monto > max
            ? $"No puedes retirar más de lo que hay en gaveta. Máximo: ${max:N2}."
            : string.Empty;
    }


    private Dictionary<string, int>? Desglose()
    {
        var usados = Billetes.Where(b => b.Piezas > 0).ToList();
        return usados.Count == 0 ? null : usados.ToDictionary(b => b.Valor.ToString(CultureInfo.InvariantCulture), b => b.Piezas);
    }


    [RelayCommand]
    public async Task ConfirmarAsync()
    {
        if (!PuedeConfirmar)
            return;

        MensajeError = string.Empty;

        if (Monto <= 0)
        {
            MensajeError = "Escribe el monto a retirar (o cuenta los billetes).";
            return;
        }

        if (!ReintentaPendiente && Disponible is { } max && Monto > max)
        {
            MensajeError = $"No puedes retirar más de lo que hay en gaveta. Máximo: ${max:N2}.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SupervisorUsuario) || string.IsNullOrEmpty(SupervisorPassword))
        {
            MensajeError = "El supervisor debe escribir su usuario y contraseña para autorizar.";
            return;
        }

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para hacer retiros de efectivo.";
            return;
        }

        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.RegistrarAsync(new RegistrarRetiroRequest
            {
                UuidOperacion = _uuid,
                IdTurno = PosSession.IdTurno,
                IdCaja = PosSession.IdCaja,
                Monto = Monto,
                Desglose = Desglose(),
                Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim(),
                SupervisorUsuario = SupervisorUsuario.Trim(),
                SupervisorPassword = SupervisorPassword
            });

            if (respuesta.Codigo == RetirosService.SinRespuesta)
            {
                // El servidor pudo guardarlo: se conserva el uuid para el reintento.
                _pendiente = new RetiroPendiente(_uuid, PosSession.IdTurno, Monto,
                    string.IsNullOrWhiteSpace(Observaciones) ? string.Empty : Observaciones.Trim());
            }
            else if (respuesta.Ok && respuesta.Data is not null)
            {
                _pendiente = null;
            }

            if (!respuesta.Ok || respuesta.Data is null)
            {
                if (respuesta.Data?.EfectivoDisponible is { } maximo)
                {
                    Disponible = maximo;
                    TextoDisponible = $"${maximo:N2}";
                }

                MensajeError = respuesta.Msg ?? "No fue posible registrar el retiro.";

                // Si la contraseña estuvo mal, se borra para volver a escribirla.
                if (respuesta.Codigo is "AUTORIZACION_INVALIDA" or "AUTORIZADOR_BLOQUEADO")
                    SupervisorPassword = string.Empty;

                return;
            }

            var retiro = respuesta.Data;
            retiro.Cajero ??= PosSession.NombreUsuario;

            // Para el vale (efectivo en caja vs. retirado): si el servidor no
            // lo manda, se usa lo que se consultó al abrir el retiro.
            if (retiro.DisponibleAntes is null && Disponible is { } antes && !retiro.Idempotente)
            {
                retiro.DisponibleAntes = antes;
                retiro.DisponibleNuevo ??= antes - retiro.Monto;
            }
            Resultado = retiro;
            SupervisorPassword = string.Empty;

            if (retiro.DisponibleNuevo is { } nuevo)
            {
                Disponible = nuevo;
                TextoDisponible = $"${nuevo:N2}";
            }

            TextoResultado = (retiro.Idempotente
                                 ? $"El retiro {retiro.TextoFolio} por ${retiro.Monto:N2} ya estaba registrado (no se duplicó). "
                                 : $"Retiro {retiro.TextoFolio} por ${retiro.Monto:N2} autorizado por {retiro.Supervisor}. ") +
                             "Se imprimen 2 vales: uno queda en la gaveta y el otro va con el efectivo a bóveda.";

            if (Imprimir is not null && !await Imprimir(retiro))
                TextoResultado += " No se pudieron imprimir los vales: usa «Reimprimir vales».";

            _ = CargarRetirosTurnoAsync();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private async Task ReimprimirAsync()
    {
        if (Resultado is not null && Imprimir is not null)
            await Imprimir(Resultado);
    }


    private static decimal? LeerMonto(string texto)
    {
        var limpio = (texto ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
        return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var valor) && valor > 0
            ? Math.Round(valor, 2)
            : null;
    }
}
