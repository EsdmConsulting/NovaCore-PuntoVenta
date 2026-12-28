using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>Un renglón de la tabla del mostrador: el número y su detalle.</summary>
public sealed class RenglonTicket
{
    public RenglonTicket(int numero, DetalleVenta detalle)
    {
        Numero = numero;
        Detalle = detalle;
    }

    public int Numero { get; }

    public string TextoNumero => Numero.ToString("00");

    public DetalleVenta Detalle { get; }
}


/// <summary>
/// Vista mostrador (por equipo): con productos en el ticket, el catálogo se
/// cambia por una tabla grande del ticket y la columna derecha muestra el
/// renglón activo en grande. Al escribir en el buscador (o con F1) vuelve el
/// catálogo para elegir; al agregar, regresa la tabla.
/// </summary>
public partial class VentasViewModel
{
    public ObservableCollection<RenglonTicket> RenglonesTicket { get; } = new();

    public bool VistaMostrador => VistaVentaConfigurationService.EsMostrador;

    /// <summary>El botón junto a «Mis notas» dice a qué vista cambia.</summary>
    public string TextoBotonVista => VistaMostrador ? "Vista completa" : "Vista simple";

    public Avalonia.Media.Geometry IconoBotonVista => Avalonia.Media.Geometry.Parse(VistaMostrador
        ? "M3 3h8v8H3V3zm10 0h8v8h-8V3zM3 13h8v8H3v-8zm10 0h8v8h-8v-8z"
        : "M3 5h18v2H3V5zm0 6h18v2H3v-2zm0 6h18v2H3v-2z");

    /// <summary>F1 en la vista mostrador: ver el catálogo aunque no se haya escrito nada.</summary>
    [ObservableProperty]
    private bool _catalogoForzadoMostrador;

    /// <summary>La tabla grande del ticket en lugar del catálogo.</summary>
    public bool MostrarTicketMostrador =>
        UsaTablaTicket &&
        (Carrito.Count > 0 || ModoCajaRapida) &&
        string.IsNullOrWhiteSpace(TextoBusqueda) &&
        !CatalogoForzadoMostrador;

    public bool MostrarCatalogo => !MostrarTicketMostrador && !ModoCajaRapida;

    /// <summary>Caja rápida con búsqueda: los resultados en lista (sin mouse).</summary>
    public bool MostrarResultadosCajaRapida => !MostrarTicketMostrador && ModoCajaRapida;

    /// <summary>Columna derecha: las tarjetas de siempre o el renglón activo en grande.</summary>
    public bool MostrarListaCarritoNormal => Carrito.Count > 0 && !UsaTablaTicket;

    public bool MostrarResumenMostrador => Carrito.Count > 0 && UsaTablaTicket;

    public int NumeroRenglonActivo =>
        RenglonActivo is null ? 0 : Carrito.IndexOf(RenglonActivo) + 1;

    public string TextoRenglonActivo =>
        RenglonActivo is null ? string.Empty : $"RENGLÓN {NumeroRenglonActivo} DE {Carrito.Count}";

    public string TextoRenglonesTicket =>
        Carrito.Count == 1 ? "1 renglón" : $"{Carrito.Count} renglones";

    public string TextoAyudaMostrador =>
        ModoCajaRapida
            ? "↑↓ renglón · ←→ quitar/agregar · Supr/⌫ quitar · Enter cobrar · F9 cliente"
            : EsTecladoSan
            ? "↑↓ renglón · F2 cantidad · F4 precio · Supr quitar · F1 catálogo · Shift+F1 vista completa"
            : "↑↓ renglón · doble clic: cantidad · F1 catálogo · Shift+F1 vista completa";


    private void IniciarVistaMostrador()
    {
        Carrito.CollectionChanged += (_, _) =>
        {
            ReconstruirRenglonesTicket();

            // Al agregar o quitar, vuelve la tabla.
            CatalogoForzadoMostrador = false;
            NotificarVistaMostrador();
        };

        PropertyChanged += VistaMostrador_PropertyChanged;

        _alCambiarVistaVenta = () =>
        {
            if (RenglonActivo is not null)
                RenglonActivo.EsActivo = ResaltarRenglonActivo;

            CatalogoForzadoMostrador = false;
            NotificarVistaMostrador();
        };

        VistaVentaConfigurationService.Cambio += _alCambiarVistaVenta;
    }

    // Evento estático: se guarda para quitarlo en Liberar().
    private System.Action? _alCambiarVistaVenta;


    private void VistaMostrador_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(TextoBusqueda):
            case nameof(CatalogoForzadoMostrador):
                OnPropertyChanged(nameof(MostrarTicketMostrador));
                OnPropertyChanged(nameof(MostrarCatalogo));
                OnPropertyChanged(nameof(MostrarResultadosCajaRapida));
                break;

            case nameof(RenglonActivo):
                OnPropertyChanged(nameof(NumeroRenglonActivo));
                OnPropertyChanged(nameof(TextoRenglonActivo));
                break;

            case nameof(EsTecladoSan):
                OnPropertyChanged(nameof(TextoAyudaMostrador));
                break;
        }
    }


    private void ReconstruirRenglonesTicket()
    {
        RenglonesTicket.Clear();

        for (var i = 0; i < Carrito.Count; i++)
            RenglonesTicket.Add(new RenglonTicket(i + 1, Carrito[i]));
    }


    private void NotificarVistaMostrador()
    {
        OnPropertyChanged(nameof(VistaMostrador));
        OnPropertyChanged(nameof(TextoBotonVista));
        OnPropertyChanged(nameof(IconoBotonVista));
        OnPropertyChanged(nameof(UsaTablaTicket));
        OnPropertyChanged(nameof(ResaltarRenglonActivo));
        OnPropertyChanged(nameof(MostrarBotonVistaNormal));
        OnPropertyChanged(nameof(MostrarTicketMostrador));
        OnPropertyChanged(nameof(MostrarCatalogo));
        OnPropertyChanged(nameof(MostrarResultadosCajaRapida));
        OnPropertyChanged(nameof(MostrarListaCarritoNormal));
        OnPropertyChanged(nameof(MostrarResumenMostrador));
        OnPropertyChanged(nameof(NumeroRenglonActivo));
        OnPropertyChanged(nameof(TextoRenglonActivo));
        OnPropertyChanged(nameof(TextoRenglonesTicket));
    }


    [RelayCommand]
    private void CambiarVistaMostrador() =>
        VistaVentaConfigurationService.Guardar(!VistaMostrador);


    /// <summary>F1 en la vista mostrador: alterna entre la tabla y el catálogo.</summary>
    public void AlternarCatalogoMostrador() =>
        CatalogoForzadoMostrador = !CatalogoForzadoMostrador;


    [RelayCommand]
    private void SeleccionarRenglonTicket(RenglonTicket? renglon)
    {
        if (renglon is not null)
            RenglonActivo = renglon.Detalle;
    }
}


/// <summary>Renglones pares de la tabla (bandas alternadas).</summary>
public sealed class ParConverter : Avalonia.Data.Converters.IValueConverter
{
    public static readonly ParConverter Instancia = new();

    public object? Convert(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        value is int n && n % 2 == 0;

    public object? ConvertBack(object? value, System.Type targetType, object? parameter, System.Globalization.CultureInfo culture) =>
        throw new System.NotSupportedException();
}
