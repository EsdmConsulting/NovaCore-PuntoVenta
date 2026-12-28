using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// A granel por importe («$50 de…»): la vista pide el monto y aquí se
/// aplica. Por peso cambia la cantidad (kg/g); por pieza con contenido
/// (bolsa de 1 KG = 0.025 BULTO) cambia el contenido y el precio va en
/// proporción, como «Contiene: …».
/// </summary>
public partial class VentasViewModel
{
    /// <summary>VentasView abre la ventana del importe.</summary>
    public event Action<DetalleVenta>? SolicitarVentaPorImporte;


    [RelayCommand]
    private void VenderPorImporte(DetalleVenta? detalle)
    {
        if (detalle is null || !detalle.PuedeVenderPorImporte)
            return;

        if (detalle.IdDetalle <= 0 && !UsarVentaLocal())
        {
            MensajeError = "El producto todavía no está listo para modificar.";
            return;
        }

        MensajeError = string.Empty;
        SolicitarVentaPorImporte?.Invoke(detalle);
    }


    /// <summary>La vista confirmó: peso nuevo (por peso) o contenido nuevo (por pieza).</summary>
    public async Task AplicarVentaPorImporteAsync(DetalleVenta detalle, decimal resultado)
    {
        if (resultado <= 0m)
            return;

        if (detalle.EsVentaPorPeso)
            await ActualizarCantidadManualAsync(detalle, resultado);
        else
            await CambiarContenidoRenglonAsync(detalle, resultado);
    }
}
