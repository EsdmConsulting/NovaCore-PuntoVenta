using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Surtido;
using NovaCoreESDM.Services.Surtido;

namespace NovaCoreESDM.ViewModels.Surtido;

/// <summary>
/// Checador de andén: se escanea la orden de surtido (SURT-123), se ve el
/// pedido sin precios y con Enter se marca como entregado. Si la orden ya se
/// entregó (copia o segundo escaneo) se bloquea con alerta roja y sonido.
/// </summary>
public partial class ChecadorAndenViewModel : ViewModelBase
{
    private readonly SurtidoService _servicio = new();

    /// <summary>La vista suena la alerta (entregado, cancelado, sin cobrar).</summary>
    public Action? Alertar { get; set; }

    /// <summary>La vista regresa el foco al campo de escaneo.</summary>
    public Action? EnfocarEscaneo { get; set; }


    [ObservableProperty]
    private string codigoEscaneado = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayConsulta), nameof(PuedeEntregar))]
    private ConsultaSurtido? consulta;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeEntregar))]
    private bool estaCargando;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    private string mensajeInfo = string.Empty;

    /// <summary>Se acaba de entregar en esta pantalla (verde grande).</summary>
    [ObservableProperty]
    private bool recienEntregado;

    [ObservableProperty]
    private string textoEntregaReciente = string.Empty;

    [ObservableProperty]
    private string textoActualizacion = string.Empty;

    public ObservableCollection<SurtidoPendiente> Pendientes { get; } = new();

    public bool HayConsulta => Consulta is not null;

    public bool PuedeEntregar => Consulta?.EsPendiente == true && !EstaCargando && !RecienEntregado;

    public bool SinPendientes => Pendientes.Count == 0;

    public string TextoPendientes =>
        Pendientes.Count switch
        {
            0 => "Sin pedidos por entregar",
            1 => "1 pedido por entregar",
            _ => $"{Pendientes.Count} pedidos por entregar"
        };


    public async Task IniciarAsync()
    {
        LimpiarPantalla();
        await CargarPendientesAsync();
        EnfocarEscaneo?.Invoke();
    }


    // =========================================================
    // ESCANEAR (Enter en el campo)
    // =========================================================

    /// <summary>
    /// Enter en el escáner: si el código es el mismo pedido pendiente que ya
    /// se ve, se confirma la entrega (doble escaneo = entregar).
    /// </summary>
    [RelayCommand]
    private async Task EscanearAsync()
    {
        var codigo = CodigoEscaneado.Trim();
        CodigoEscaneado = string.Empty;

        if (codigo.Length == 0)
        {
            if (PuedeEntregar)
                await EntregarAsync();
            return;
        }

        if (PuedeEntregar && EsMismoPedido(codigo, Consulta!))
        {
            await EntregarAsync();
            return;
        }

        await ConsultarAsync(codigo);
    }


    [RelayCommand]
    private Task AbrirPendienteAsync(SurtidoPendiente? pendiente) =>
        pendiente is null ? Task.CompletedTask : ConsultarAsync($"SURT-{pendiente.IdVenta}");


    private async Task ConsultarAsync(string codigo)
    {
        MensajeError = string.Empty;
        MensajeInfo = string.Empty;
        RecienEntregado = false;
        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.ConsultarAsync(codigo);

            if (!respuesta.Ok || respuesta.Data is null)
            {
                Consulta = null;
                MensajeError = respuesta.Msg ?? "No se encontró la orden de surtido.";
                Alertar?.Invoke();
                return;
            }

            Consulta = respuesta.Data;

            if (!Consulta.EsPendiente)
                Alertar?.Invoke();
        }
        finally
        {
            EstaCargando = false;
            EnfocarEscaneo?.Invoke();
        }
    }


    // =========================================================
    // ENTREGAR
    // =========================================================

    [RelayCommand]
    private async Task EntregarAsync()
    {
        if (!PuedeEntregar || Consulta is null)
            return;

        var pedido = Consulta;
        MensajeError = string.Empty;
        EstaCargando = true;

        try
        {
            var respuesta = await _servicio.EntregarAsync(pedido.IdVenta, null);

            if (!respuesta.Ok)
            {
                // Alguien lo entregó primero (otro checador o un segundo escaneo).
                if (respuesta.Codigo == "YA_ENTREGADO")
                {
                    pedido.EstadoEntrega = EstadoEntrega.Entregado;
                    pedido.Entrega = respuesta.Data?.Entrega ?? new EntregaSurtido
                    {
                        Fecha = respuesta.Data?.Fecha,
                        Usuario = respuesta.Data?.Usuario
                    };
                    Consulta = null;
                    Consulta = pedido;
                }

                MensajeError = respuesta.Msg ?? "No fue posible registrar la entrega.";
                Alertar?.Invoke();
                return;
            }

            RecienEntregado = true;
            TextoEntregaReciente = $"{pedido.TextoNumero} {pedido.TextoNombre} entregado";
            MensajeInfo = $"{pedido.TextoNumero} · {pedido.TextoNombre}: entrega registrada {DateTime.Now:HH:mm}.";

            QuitarPendiente(pedido.IdVenta);
        }
        finally
        {
            EstaCargando = false;
            OnPropertyChanged(nameof(PuedeEntregar));
            EnfocarEscaneo?.Invoke();
        }
    }


    [RelayCommand]
    private void Limpiar()
    {
        LimpiarPantalla();
        EnfocarEscaneo?.Invoke();
    }


    private void LimpiarPantalla()
    {
        Consulta = null;
        CodigoEscaneado = string.Empty;
        MensajeError = string.Empty;
        MensajeInfo = string.Empty;
        RecienEntregado = false;
        TextoEntregaReciente = string.Empty;
    }


    // =========================================================
    // PEDIDOS POR ENTREGAR (lado derecho, se actualiza solo)
    // =========================================================

    [RelayCommand]
    public async Task CargarPendientesAsync()
    {
        var respuesta = await _servicio.ObtenerPendientesAsync();

        if (!respuesta.Ok)
        {
            // Sin lista no se detiene el checador: solo se avisa abajo.
            TextoActualizacion = respuesta.Msg ?? "No se pudo consultar la lista.";
            return;
        }

        Pendientes.Clear();

        foreach (var pendiente in respuesta.Data ?? new())
            Pendientes.Add(pendiente);

        TextoActualizacion = $"Actualizado {DateTime.Now:HH:mm}";
        NotificarPendientes();
    }


    private void QuitarPendiente(int idVenta)
    {
        for (var i = Pendientes.Count - 1; i >= 0; i--)
            if (Pendientes[i].IdVenta == idVenta)
                Pendientes.RemoveAt(i);

        NotificarPendientes();
    }


    private void NotificarPendientes()
    {
        OnPropertyChanged(nameof(SinPendientes));
        OnPropertyChanged(nameof(TextoPendientes));
    }


    partial void OnRecienEntregadoChanged(bool value) => OnPropertyChanged(nameof(PuedeEntregar));


    /// <summary>«SURT-123», «123» o el pase/folio del pedido que ya está en pantalla.</summary>
    private static bool EsMismoPedido(string codigo, ConsultaSurtido pedido)
    {
        var texto = codigo.Trim().ToUpperInvariant();

        foreach (var prefijo in new[] { "SURT-", "PASE-" })
            if (texto.StartsWith(prefijo, StringComparison.Ordinal))
                texto = texto[prefijo.Length..];

        return texto == pedido.IdVenta.ToString() ||
               string.Equals(texto, pedido.FolioTicket, StringComparison.OrdinalIgnoreCase);
    }
}
