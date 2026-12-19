using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace NovaCoreESDM.ViewModels.Abonos;

/// <summary>Textos del abono que se usan en pantalla y en el comprobante.</summary>
public static class AbonoMensajes
{
    public const string EntregaFactura = "Se comunicarán con el cliente para la entrega de su factura.";
}

/// <summary>«¿Requiere factura?» Sí / No en el abono a crédito. Con «Sí» se avisa que se comunicarán con el cliente.</summary>
public partial class AbonoCreditoViewModel
{
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoRequiereFactura))]
    private bool requiereFactura;

    public bool NoRequiereFactura => !RequiereFactura;

    [RelayCommand]
    private void ElegirRequiereFactura(string? valor) => RequiereFactura = valor == "SI";
}
