using System.Collections.Specialized;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using NovaCoreESDM.Models;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Teclado estilo SAN (especificación Luis Fer, sección 6). Se activa por
/// equipo en Configuración; sin activarlo todo sigue igual.
///
/// Aquí vive el «renglón activo» del carrito: el último producto agregado
/// queda activo y ↑/↓ lo mueven. F2 (cantidad), F4 (precio), F9
/// (existencias) y Supr (quitar) actúan sobre él. Las teclas las atiende
/// la vista (VentasView.TecladoSan).
/// </summary>
public partial class VentasViewModel
{
    public bool EsTecladoSan => TecladoConfigurationService.EsSan;

    public bool EsTecladoNovaCore => !EsTecladoSan;

    /// <summary>F6 en SAN: cobra en la caja que cobra; envía a caja en la que solo vende.</summary>
    public string TextoF6San => PosSession.CajaSoloVende ? "Enviar a caja" : "Cobrar";

    /// <summary>F8 en SAN abre la bandeja de cobro; la caja que solo vende no tiene.</summary>
    public bool MostrarF8San => !PosSession.CajaSoloVende;

    // Etiquetas de tecla en los botones de la pantalla de venta.
    public string TeclaCobrar => EsTecladoSan ? "F6" : "F10";
    public string TeclaCliente => EsTecladoSan ? "F5" : "F9";
    /// <summary>En SAN, la caja que cobra usa F6 para cobrar: enviar a otra caja queda sin tecla.</summary>
    public string TeclaEnviarOtraCaja => EsTecladoSan && !PosSession.CajaSoloVende ? string.Empty : "F6";

    [ObservableProperty]
    private DetalleVenta? _renglonActivo;


    partial void OnRenglonActivoChanged(DetalleVenta? oldValue, DetalleVenta? newValue)
    {
        if (oldValue is not null)
            oldValue.EsActivo = false;

        if (newValue is not null)
            newValue.EsActivo = EsTecladoSan;
    }


    private void IniciarTecladoSan()
    {
        Carrito.CollectionChanged += Carrito_CambioRenglonActivo;

        TecladoConfigurationService.Cambio += () =>
        {
            RefrescarTecladoSan();

            if (RenglonActivo is not null)
                RenglonActivo.EsActivo = EsTecladoSan;
        };
    }


    /// <summary>Lo llama la vista al entrar, por si cambió la caja (solo vende / cobra).</summary>
    public void RefrescarTecladoSan()
    {
        OnPropertyChanged(nameof(EsTecladoSan));
        OnPropertyChanged(nameof(EsTecladoNovaCore));
        OnPropertyChanged(nameof(TextoF6San));
        OnPropertyChanged(nameof(MostrarF8San));
        OnPropertyChanged(nameof(TeclaCobrar));
        OnPropertyChanged(nameof(TeclaCliente));
        OnPropertyChanged(nameof(TeclaEnviarOtraCaja));
        OnPropertyChanged(nameof(TeclaPedidoAnticipado));
    }


    private void Carrito_CambioRenglonActivo(object? sender, NotifyCollectionChangedEventArgs e)
    {
        switch (e.Action)
        {
            // Lo recién agregado queda activo (como en SAN: se captura y se
            // corrige el renglón que se acaba de pasar).
            case NotifyCollectionChangedAction.Add when e.NewItems is { Count: > 0 }:
                RenglonActivo = e.NewItems[^1] as DetalleVenta;
                break;

            case NotifyCollectionChangedAction.Reset:
                RenglonActivo = Carrito.LastOrDefault();
                break;

            default:
                if (RenglonActivo is null || !Carrito.Contains(RenglonActivo))
                    RenglonActivo = Carrito.LastOrDefault();
                break;
        }
    }


    /// <summary>↑ / ↓: mueve el renglón activo. Devuelve false si no hay renglones.</summary>
    public bool MoverRenglonActivo(int delta)
    {
        if (Carrito.Count == 0)
            return false;

        var indice = RenglonActivo is null ? -1 : Carrito.IndexOf(RenglonActivo);

        indice = indice < 0
            ? (delta > 0 ? 0 : Carrito.Count - 1)
            : System.Math.Clamp(indice + delta, 0, Carrito.Count - 1);

        RenglonActivo = Carrito[indice];
        return true;
    }
}
