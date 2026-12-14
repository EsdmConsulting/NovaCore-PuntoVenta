using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Serialization;

using Avalonia.Media.Imaging;

using CommunityToolkit.Mvvm.ComponentModel;

using NovaCoreESDM.Services.Api;
using NovaCoreESDM.ViewModels.Ventas;


namespace NovaCoreESDM.Models.Productos;


public partial class ProductoCatalogo : ObservableObject
{
    [JsonPropertyName("Id")]
    public int Id { get; set; }


    [JsonPropertyName("Codigo")]
    public string Codigo { get; set; } =
        string.Empty;


    [JsonPropertyName("Sku")]
    public string Sku { get; set; } =
        string.Empty;


    [JsonPropertyName("CodigoBarras")]
    public string CodigoBarras { get; set; } =
        string.Empty;


    [JsonPropertyName("NombreComercial")]
    public string NombreComercial { get; set; } =
        string.Empty;


    [JsonPropertyName("Descripcion")]
    public string Descripcion { get; set; } =
        string.Empty;


    [JsonPropertyName("Categoria")]
    public string Categoria { get; set; } =
        string.Empty;


    [JsonPropertyName("Subcategoria")]
    public string Subcategoria { get; set; } =
        string.Empty;


    [JsonPropertyName("Familia")]
    public string Familia { get; set; } =
        string.Empty;


    [JsonPropertyName("Marca")]
    public string Marca { get; set; } =
        string.Empty;


    [JsonPropertyName("UnidadMedidaBase")]
    public string UnidadMedidaBase { get; set; } =
        string.Empty;


    [JsonPropertyName("AplicaInventario")]
    public bool AplicaInventario { get; set; }


    [JsonPropertyName("AplicaVenta")]
    public bool AplicaVenta { get; set; }


    [JsonPropertyName("AplicaCompra")]
    public bool AplicaCompra { get; set; }


    // =========================================================
    // RUTA DE IMAGEN DEVUELTA POR LA API
    // =========================================================

    [JsonPropertyName("ImagenRuta")]
    public string? ImagenRuta { get; set; }


    // =========================================================
    // URL COMPLETA DE LA IMAGEN
    // =========================================================

    [JsonIgnore]
    public Uri? ImagenUrl
    {
        get
        {
            if (string.IsNullOrWhiteSpace(
                    ImagenRuta))
            {
                return null;
            }


            var baseAddress =
                ApiClient.Http.BaseAddress;


            if (baseAddress is null)
                return null;


            return new Uri(
                baseAddress,
                ImagenRuta.TrimStart('/')
            );
        }
    }


    // =========================================================
    // BITMAP CARGADO EN MEMORIA
    // =========================================================

    [ObservableProperty]
    [property: JsonIgnore]
    private Bitmap? _imagenBitmap;


    // =========================================================
    // ESTADO VISUAL DE LA IMAGEN
    // =========================================================

    [JsonIgnore]
    public bool TieneImagenCargada =>
        ImagenBitmap is not null;


    [JsonIgnore]
    public bool MostrarPlaceholderImagen =>
        ImagenBitmap is null;


    // =========================================================
    // NOTIFICAR CAMBIOS DE VISIBILIDAD
    // =========================================================

    partial void OnImagenBitmapChanged(
        Bitmap? value)
    {
        OnPropertyChanged(
            nameof(TieneImagenCargada));


        OnPropertyChanged(
            nameof(MostrarPlaceholderImagen));
    }


    [JsonPropertyName("Estatus")]
    public int Estatus { get; set; }


    [JsonPropertyName("Presentaciones")]
    public List<PresentacionProducto>
        Presentaciones { get; set; } =
            new();


    [JsonPropertyName("Disponibilidad")]
    public List<DisponibilidadProducto>
        Disponibilidad { get; set; } =
            new();


    // =========================================================
    // PRECIOS EN LA TARJETA DEL BUSCADOR
    // =========================================================
    //
    // Todos los precios vigentes de la presentación base (o de la
    // primera activa): primero con el que entra a la venta y después
    // los demás (MAYOREO, DISTRIBUIDOR…). Solo informativo: el
    // precio final lo resuelve el servidor al agregar.
    // =========================================================

    [JsonIgnore]
    public PresentacionProducto? PresentacionTarjeta =>
        Presentaciones
            .Where(p => p is not null && p.Estatus == 1)
            .OrderByDescending(p => p.EsBase)
            .FirstOrDefault();

    /// <summary>«Precios por Caja» cuando hay varias presentaciones.</summary>
    [JsonIgnore]
    public string TextoPresentacionTarjeta =>
        PresentacionTarjeta is { } presentacion &&
        Presentaciones.Count(p => p is not null && p.Estatus == 1) > 1
            ? $"Precios por {presentacion.NombrePresentacion}"
            : string.Empty;

    [JsonIgnore]
    public bool TienePresentacionTarjeta =>
        TextoPresentacionTarjeta.Length > 0;

    [JsonIgnore]
    public List<PrecioTarjeta> PreciosTarjeta
    {
        get
        {
            if (PresentacionTarjeta is not { } presentacion)
                return new List<PrecioTarjeta>();

            var principal = PrecioAplicable.Resolver(presentacion);

            var precios = new List<PrecioTarjeta>();

            if (principal is { } p)
                precios.Add(new PrecioTarjeta(PrecioAplicable.NombreTipo(p.Tipo), p.Precio, true));

            precios.AddRange(
                PrecioAplicable.Otros(presentacion, principal?.Tipo)
                    .Select(o => new PrecioTarjeta(PrecioAplicable.NombreTipo(o.Tipo), o.Precio, false)));

            return precios;
        }
    }


    // =========================================================
    // EXISTENCIA EN LA TARJETA DEL BUSCADOR
    // =========================================================
    //
    // Lo disponible de la presentación base en la sucursal (lo manda el
    // catálogo; se actualiza con lo que confirma el servidor al agregar,
    // cambiar o quitar productos en esta caja).
    // =========================================================

    [JsonIgnore]
    public bool MuestraExistenciaTarjeta =>
        PresentacionTarjeta is { TieneInventarioConfigurado: true };

    [JsonIgnore]
    public bool SinExistenciaTarjeta =>
        PresentacionTarjeta is { TieneInventarioConfigurado: true } presentacion &&
        presentacion.ExistenciaDisponible <= 0m;

    [JsonIgnore]
    public string TextoExistenciaTarjeta
    {
        get
        {
            if (PresentacionTarjeta is not { TieneInventarioConfigurado: true } presentacion)
                return string.Empty;

            if (presentacion.ExistenciaDisponible <= 0m)
                return "Sin existencia";

            var unidad = !string.IsNullOrWhiteSpace(presentacion.UnidadMedida)
                ? presentacion.UnidadMedida.Trim()
                : presentacion.NombrePresentacion.Trim();

            return $"Existencia: {presentacion.ExistenciaDisponible:#,##0.###} {unidad}".TrimEnd();
        }
    }


    /// <summary>
    /// El servidor confirmó lo disponible de una presentación: se pasa a la
    /// base y de ahí a las demás presentaciones del producto.
    /// </summary>
    public void ActualizarExistencia(int idPresentacion, decimal disponible)
    {
        var confirmada = Presentaciones.FirstOrDefault(p => p is not null && p.Id == idPresentacion);

        if (confirmada is null)
            return;

        static decimal Factor(PresentacionProducto p) => p.FactorConversion > 0m ? p.FactorConversion : 1m;

        var enBase = disponible * Factor(confirmada);

        foreach (var presentacion in Presentaciones.Where(p => p is not null && p.TieneInventarioConfigurado))
            presentacion.ExistenciaDisponible = Math.Round(enBase / Factor(presentacion), 4);

        confirmada.ExistenciaDisponible = disponible;

        OnPropertyChanged(nameof(MuestraExistenciaTarjeta));
        OnPropertyChanged(nameof(SinExistenciaTarjeta));
        OnPropertyChanged(nameof(TextoExistenciaTarjeta));
    }
}


/// <summary>Un renglón de precio en la tarjeta del buscador.</summary>
public record PrecioTarjeta(string Nombre, decimal Precio, bool EsPrincipal)
{
    public string TextoPrecio => $"${Precio:N2}";
}