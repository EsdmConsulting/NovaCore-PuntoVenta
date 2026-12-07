using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NovaCoreESDM.Models;

public partial class Producto : ObservableObject
{
    public int Id { get; set; }

    public int IdPresentacion { get; set; }

    public string Codigo { get; set; } =
        string.Empty;

    public string CodigoBarras { get; set; } =
        string.Empty;

    public string Nombre { get; set; } =
        string.Empty;

    public string NombrePresentacion { get; set; } =
        string.Empty;

    public string Categoria { get; set; } =
        string.Empty;

    public decimal Precio { get; set; }

    public decimal FactorConversion { get; set; } = 1;

    public string UnidadMedida { get; set; } =
        string.Empty;

    public string Inicial { get; set; } =
        string.Empty;

    public string FondoHex { get; set; } =
        "#EFF6FF";

    public string ColorHex { get; set; } =
        "#2563EB";

    [ObservableProperty]
    private Bitmap? _imagenBitmap;

    /// <summary>
    /// El renglón cambió de presentación (misma línea, otro empaque):
    /// actualiza los datos y avisa a la pantalla.
    /// </summary>
    /// <summary>Cuánto contiene el renglón (solo esta venta; el catálogo no cambia).</summary>
    public void CambiarContenido(decimal factorConversion)
    {
        FactorConversion = factorConversion > 0 ? factorConversion : 1m;
        OnPropertyChanged(nameof(FactorConversion));
    }

    public void CambiarPresentacion(
        int idPresentacion,
        string nombrePresentacion,
        decimal factorConversion,
        string unidadMedida,
        string codigoBarras)
    {
        IdPresentacion = idPresentacion;
        NombrePresentacion = nombrePresentacion;
        FactorConversion = factorConversion > 0 ? factorConversion : 1m;
        UnidadMedida = unidadMedida;

        if (!string.IsNullOrWhiteSpace(codigoBarras))
            CodigoBarras = codigoBarras;

        OnPropertyChanged(nameof(IdPresentacion));
        OnPropertyChanged(nameof(NombrePresentacion));
        OnPropertyChanged(nameof(FactorConversion));
        OnPropertyChanged(nameof(UnidadMedida));
        OnPropertyChanged(nameof(CodigoBarras));
    }

    public bool TieneImagenCargada =>
        ImagenBitmap is not null;

    public bool MostrarPlaceholderImagen =>
        ImagenBitmap is null;

    partial void OnImagenBitmapChanged(
        Bitmap? value)
    {
        OnPropertyChanged(
            nameof(TieneImagenCargada));

        OnPropertyChanged(
            nameof(MostrarPlaceholderImagen));
    }
}
