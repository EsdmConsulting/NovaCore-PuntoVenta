using System;
using System.Threading.Tasks;
using Avalonia.Threading;
using NovaCoreESDM.Models.Session;

namespace NovaCoreESDM.Services.Retiros;

/// <summary>
/// Revisa cada 2 minutos si el efectivo teórico de la gaveta pasó el límite
/// de la caja (limite_efectivo_gaveta). Solo avisa; nunca bloquea ventas.
/// </summary>
public static class AlertaEfectivo
{
    private static readonly RetirosService Servicio = new();
    private static DispatcherTimer? _timer;
    private static bool _revisando;

    public static bool Activa { get; private set; }
    public static string Texto { get; private set; } = string.Empty;

    /// <summary>Explicación completa para el tooltip (tope y qué hacer).</summary>
    public static string Detalle { get; private set; } = string.Empty;

    public static event Action? Cambio;


    public static void Iniciar()
    {
        if (_timer is not null)
            return;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(2) };
        _timer.Tick += async (_, _) => await RevisarAsync();
        _timer.Start();
        RevisarAhora();
    }


    public static void RevisarAhora() => _ = RevisarAsync();


    private static async Task RevisarAsync()
    {
        if (_revisando)
            return;

        _revisando = true;

        try
        {
            var activa = false;
            var texto = string.Empty;
            var detalle = string.Empty;

            if (PosSession.TieneTurnoActivo && !PosSession.CajaSoloVende)
            {
                var r = await Servicio.DisponibleAsync(PosSession.IdTurno);
                if (r.Ok && r.Data is { AlertaLimite: true } d)
                {
                    activa = true;
                    // Corto en el encabezado; el detalle va en el tooltip.
                    texto = d.Limite is { } tope
                        ? $"Efectivo ${d.Disponible:N0} · tope ${tope:N0}"
                        : $"Efectivo alto · ${d.Disponible:N0}";
                    detalle = d.Limite is { } limite
                        ? $"Hay ${d.Disponible:N0} en gaveta y el tope de la caja es ${limite:N0}. Pide un retiro parcial (F4 o clic aquí)."
                        : $"Hay ${d.Disponible:N0} en gaveta. Pide un retiro parcial (F4 o clic aquí).";
                }
            }

            if (activa != Activa || texto != Texto)
            {
                Activa = activa;
                Texto = texto;
                Detalle = detalle;
                Cambio?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"No se pudo revisar el tope de efectivo: {ex.Message}");
        }
        finally
        {
            _revisando = false;
        }
    }
}
