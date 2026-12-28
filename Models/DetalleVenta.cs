using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.ComponentModel;
using NovaCoreESDM.Models.Ventas;

namespace NovaCoreESDM.Models;

public partial class DetalleVenta : ObservableObject
{
    public int IdDetalle { get; set; }

    public Producto Producto { get; }
    
    // =========================================================
// UNIDAD DE MEDIDA
// =========================================================
//
// Unidad de medida de la presentación vendida.
//
// Ejemplos:
//
// PZA
// CAJ
// PQ
// BT
// KG
// GRA
//
// KG y GRA permiten captura de peso/cantidad fraccionaria.
// Las demás presentaciones utilizan cantidad entera.
// =========================================================

    [ObservableProperty]
    private string _unidadMedida = string.Empty;


    // =========================================================
    // CANTIDAD
    // =========================================================
    //
    // Decimal porque ahora el POS permite cantidades
    // fraccionarias.
    //
    // Ejemplos:
    //
    // 1
    // 0.500
    // 1.250
    // 2.750
    //
    // La cantidad NO modifica automáticamente el tipo
    // de precio aplicado.
    // =========================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal _cantidad = 1m;


    // =========================================================
    // PRECIO ACTUAL DE LA LÍNEA
    // =========================================================
    //
    // Este es el precio unitario confirmado por el backend.
    //
    // Una línea nueva inicia siempre con MENUDEO.
    //
    // Posteriormente el cajero puede seleccionar otro tipo
    // de precio mediante el flujo autorizado correspondiente.
    //
    // Cambiar la cantidad NO cambia este precio automáticamente.
    // =========================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Importe))]
    private decimal _precioUnitario;


    // =========================================================
    // CONFIGURACIÓN DE PRECIO
    // =========================================================
    //
    // Conservamos PrecioAutomatico y TipoPrecioMaximo
    // mientras el backend mantenga estos campos por
    // compatibilidad.
    //
    // Regla actual:
    //
    // PrecioAutomatico = true
    //     → MENUDEO
    //
    // PrecioAutomatico = false
    //     → precio seleccionado manualmente
    //
    // TipoPrecioAplicado contiene el tipo que realmente
    // está usando la línea.
    // =========================================================

    [ObservableProperty]
    private bool _precioAutomatico = true;

    [ObservableProperty]
    private string? _tipoPrecioMaximo;

    [ObservableProperty]
    private string? _tipoPrecioAplicado;

    [ObservableProperty]
    private int? _idPrecioAplicado;


    // =========================================================
    // TIPOS DE PRECIO DISPONIBLES
    // =========================================================
    //
    // La lista viene dinámicamente desde el backend.
    //
    // Ejemplos:
    //
    // MENUDEO
    // MAYOREO
    // DISTRIBUIDOR
    // ESPECIAL
    //
    // No se hardcodean aquí porque pueden existir nuevos
    // tipos de precio en el futuro.
    // =========================================================

    [ObservableProperty]
    private List<TipoPrecioDisponible> _tiposDisponibles = new();


    // =========================================================
    // INVENTARIO
    // =========================================================
    //
    // También son decimal porque el inventario puede manejar
    // cantidades fraccionarias.
    //
    // MaximoLinea representa la cantidad máxima que puede
    // quedar en esta línea respetando el inventario disponible.
    // =========================================================

    [ObservableProperty]
    private decimal _existenciaDisponible;

    [ObservableProperty]
    private decimal _maximoLinea;


    // =========================================================
    // ESTADO DE SINCRONIZACIÓN
    // =========================================================

    [ObservableProperty]
    private bool _estaSincronizando;

    /// <summary>Teclado estilo SAN: renglón sobre el que actúan F2, F4, F9 y Supr.</summary>
    [ObservableProperty]
    private bool _esActivo;

    [ObservableProperty]
    private bool _tieneErrorSincronizacion;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    public DetalleVenta(
        Producto producto,
        int idDetalle = 0)
    {
        Producto = producto;
        IdDetalle = idDetalle;

        /*
         * Inicialmente utilizamos el precio que trae Producto
         * únicamente como valor temporal.
         *
         * En cuanto el backend confirma la línea,
         * PrecioUnitario se sustituye por el precio oficial.
         *
         * Para una línea nueva el backend debe devolver
         * siempre MENUDEO.
         */
        PrecioUnitario = producto.Precio;

        // Contenido del renglón (Caja de 8 KG en vez de 10): la pantalla
        // se entera cuando cambia el factor o la presentación.
        Producto.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(Producto.FactorConversion) or nameof(Producto.NombrePresentacion))
                NotificarContenido();
        };
    }


    // =========================================================
    // CONTENIDO DEL RENGLÓN (factor solo para esta venta)
    // =========================================================
    //
    // Caja, Bulto, etc.: el cajero puede cambiar cuánto contiene SOLO
    // en este renglón (sin contraseña; el servidor deja registro). El
    // catálogo no cambia. Producto.FactorConversion es el del renglón.
    // =========================================================

    // =========================================================
    // PRECIO POR VOLUMEN (fase 3): «MAYOREO desde 3» y cuánto falta
    // para el siguiente nivel. Lo decide el servidor.
    // =========================================================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TieneEscalaAplicada), nameof(TextoEscala), nameof(TieneSiguienteEscala), nameof(TextoSiguienteEscala))]
    private NovaCoreESDM.Models.Ventas.EscalaPrecioLinea? _escala;

    public bool TieneEscalaAplicada => !string.IsNullOrWhiteSpace(Escala?.TipoAplicado);

    public string TextoEscala =>
        TieneEscalaAplicada
            ? $"{Escala!.TipoAplicado} desde {NovaCoreESDM.Models.Ventas.SiguienteEscalaPrecio.Numero(Escala.Desde ?? 0m)}"
            : string.Empty;

    public bool TieneSiguienteEscala => Escala?.Siguiente is { Desde: > 0 } && !EsPromocion;

    /// <summary>«Lleva 1 más → MAYOREO $624.91».</summary>
    public string TextoSiguienteEscala
    {
        get
        {
            if (Escala?.Siguiente is not { } siguiente)
                return string.Empty;

            var faltan = siguiente.Desde - Cantidad;

            return faltan > 0
                ? $"Lleva {NovaCoreESDM.Models.Ventas.SiguienteEscalaPrecio.Numero(faltan)} más → {siguiente.TipoPrecio} ${siguiente.PrecioUnitario:N2}"
                : $"{siguiente.TipoPrecio} ${siguiente.PrecioUnitario:N2} desde {NovaCoreESDM.Models.Ventas.SiguienteEscalaPrecio.Numero(siguiente.Desde)}";
        }
    }


    /// <summary>Factor de la presentación en el catálogo (0 = no se conoce).</summary>
    [ObservableProperty]
    private decimal _factorCatalogo;

    /// <summary>Unidad de la presentación base (KG, PZA…) para «Contiene: 10 KG».</summary>
    [ObservableProperty]
    private string _unidadBase = string.Empty;

    /// <summary>La base siempre contiene 1: no se puede cambiar.</summary>
    [ObservableProperty]
    private bool _esPresentacionBase = true;

    /// <summary>El renglón contiene distinto a lo que dice el catálogo.</summary>
    public bool ContenidoModificado =>
        FactorCatalogo > 0m && Producto.FactorConversion != FactorCatalogo;

    /// <summary>Se muestra «Contiene: …» (presentaciones que no son la base).</summary>
    public bool MuestraContenido =>
        !EsPresentacionBase && FactorCatalogo > 0m;

    public bool PuedeCambiarContenido =>
        MuestraContenido && !EstaSincronizando && !EsPromocion;

    /// <summary>A granel por importe: por peso, o pieza con contenido de la base.</summary>
    public bool PuedeVenderPorImporte =>
        !EsPromocion && !EstaSincronizando && (EsVentaPorPeso || MuestraContenido);

    public string TextoContenido =>
        $"Contiene: {FormatoContenido(Producto.FactorConversion)}";

    /// <summary>«Caja (8 KG)» cuando el contenido no es el del catálogo.</summary>
    public string TextoPresentacion =>
        ContenidoModificado
            ? $"{Producto.NombrePresentacion} ({FormatoContenido(Producto.FactorConversion)})"
            : Producto.NombrePresentacion;

    public string FormatoContenido(decimal factor) =>
        $"{factor.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture)} {UnidadBase}".Trim();

    public void NotificarContenido()
    {
        OnPropertyChanged(nameof(ContenidoModificado));
        OnPropertyChanged(nameof(MuestraContenido));
        OnPropertyChanged(nameof(PuedeCambiarContenido));
        OnPropertyChanged(nameof(PuedeVenderPorImporte));
        OnPropertyChanged(nameof(TextoContenido));
        OnPropertyChanged(nameof(TextoPresentacion));
    }

    partial void OnFactorCatalogoChanged(decimal value) => NotificarContenido();

    partial void OnUnidadBaseChanged(string value) => NotificarContenido();

    partial void OnEsPresentacionBaseChanged(bool value) => NotificarContenido();


    // =========================================================
    // IMPORTES
    // =========================================================

    // Redondeado a centavos por renglón, mitad hacia arriba, igual que el
    // servidor (PHP round): 0.477 kg × $105 = 50.085 → 50.09. Sin esto el
    // total de la caja quedaba un centavo abajo con productos de báscula y
    // el servidor no dejaba terminar la venta ya pagada.
    public decimal Importe =>
        Math.Round(PrecioUnitario * Cantidad, 2, MidpointRounding.AwayFromZero);


    // =========================================================
    // INFORMACIÓN VISUAL DEL PRECIO
    // =========================================================

    public string TextoTipoPrecio
    {
        get
        {
            if (EsPromocion)
                return !string.IsNullOrWhiteSpace(PromocionNombre)
                    ? $"PROMOCIÓN · {PromocionNombre}"
                    : PrecioUnitario <= 0m
                        ? "PROMOCIÓN · GRATIS"
                        : "PROMOCIÓN";

            if (string.IsNullOrWhiteSpace(TipoPrecioAplicado))
                return "Precio";

            return TipoPrecioAplicado;
        }
    }


    public string TextoModoPrecio =>
        PrecioAutomatico
            ? "Menudeo"
            : "Manual";


    public bool TieneTiposPrecio =>
        TiposDisponibles is { Count: > 0 };


    // =========================================================
    // INVENTARIO
    // =========================================================

    // =========================================================
    // PROMOCIÓN (CHG-0005)
    // =========================================================
    //
    // Pieza regalada con autorización: línea aparte a $0.00 con
    // tipo de precio PROMOCION. No se le suben piezas ni se le
    // cambia el precio (el servidor también lo impide).
    // =========================================================

    public const string TipoPrecioPromocion = "PROMOCION";

    /// <summary>Promoción configurada que generó la línea (fase 2), si aplica.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoTipoPrecio))]
    private string? _promocionNombre;

    public bool EsPromocion =>
        string.Equals(
            TipoPrecioAplicado?.Trim(),
            TipoPrecioPromocion,
            StringComparison.OrdinalIgnoreCase);

    /// <summary>Se puede cambiar el precio de la línea (no es promoción).</summary>
    public bool PuedeCambiarPrecioLinea =>
        !EstaSincronizando && !EsPromocion;

    /// <summary>
    /// El producto tiene otras presentaciones activas en el catálogo
    /// (lo pone VentasViewModel al entrar la línea al carrito).
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PuedeCambiarPresentacion))]
    private bool _tieneVariasPresentaciones;

    /// <summary>Se puede cambiar la presentación del renglón (no es promoción).</summary>
    public bool PuedeCambiarPresentacion =>
        TieneVariasPresentaciones && !EstaSincronizando && !EsPromocion;

    /// <summary>Se pueden regalar piezas de esta línea.</summary>
    public bool PuedeRegalar =>
        !EstaSincronizando && !EsPromocion && Cantidad > 0;


    public bool PuedeIncrementar =>
        !EsPromocion &&
        !EstaSincronizando &&
        (
            MaximoLinea <= 0 ||
            Cantidad < MaximoLinea
        );
    
    public bool EsVentaPorPeso =>
        string.Equals(
            UnidadMedida,
            "KG",
            System.StringComparison.OrdinalIgnoreCase
        )
        ||
        string.Equals(
            UnidadMedida,
            "GRA",
            System.StringComparison.OrdinalIgnoreCase
        );


    /// <summary>Etiqueta de la línea: 0 = sin tope (venta sin existencia).</summary>
    public string TextoMaximoLinea =>
        MaximoLinea > 0
            ? $"Existencia {MaximoLinea:N0}"
            : "Sin tope";


    public string TextoExistencia =>
        MaximoLinea > 0
            ? $"Máximo: {MaximoLinea:N3}"
            : "Existencia disponible";


    // =========================================================
    // CAMBIOS DE PROPIEDADES
    // =========================================================

    partial void OnCantidadChanged(decimal value)
    {
        OnPropertyChanged(
            nameof(Importe));

        OnPropertyChanged(
            nameof(PuedeRegalar));

        OnPropertyChanged(
            nameof(PuedeIncrementar));
    }


    partial void OnPrecioUnitarioChanged(decimal value)
    {
        OnPropertyChanged(
            nameof(Importe));
    }


    partial void OnTipoPrecioAplicadoChanged(string? value)
    {
        OnPropertyChanged(
            nameof(TextoTipoPrecio));

        OnPropertyChanged(
            nameof(EsPromocion));

        OnPropertyChanged(
            nameof(PuedeIncrementar));

        OnPropertyChanged(
            nameof(PuedeCambiarPrecioLinea));

        OnPropertyChanged(
            nameof(PuedeCambiarPresentacion));

        OnPropertyChanged(
            nameof(PuedeCambiarContenido));

        OnPropertyChanged(
            nameof(PuedeVenderPorImporte));

        OnPropertyChanged(
            nameof(PuedeRegalar));
    }


    partial void OnPrecioAutomaticoChanged(bool value)
    {
        OnPropertyChanged(
            nameof(TextoModoPrecio));
    }


    partial void OnTiposDisponiblesChanged(
        List<TipoPrecioDisponible> value)
    {
        OnPropertyChanged(
            nameof(TieneTiposPrecio));
    }


    partial void OnMaximoLineaChanged(decimal value)
    {
        OnPropertyChanged(
            nameof(PuedeIncrementar));

        OnPropertyChanged(
            nameof(TextoMaximoLinea));

        OnPropertyChanged(
            nameof(TextoExistencia));
    }


    partial void OnEstaSincronizandoChanged(bool value)
    {
        OnPropertyChanged(
            nameof(PuedeIncrementar));

        OnPropertyChanged(
            nameof(PuedeCambiarPrecioLinea));

        OnPropertyChanged(
            nameof(PuedeCambiarPresentacion));

        OnPropertyChanged(
            nameof(PuedeCambiarContenido));

        OnPropertyChanged(
            nameof(PuedeVenderPorImporte));

        OnPropertyChanged(
            nameof(PuedeRegalar));
    }
    
    partial void OnUnidadMedidaChanged(string value)
    {
        OnPropertyChanged(
            nameof(EsVentaPorPeso));
        OnPropertyChanged(
            nameof(PuedeVenderPorImporte));
    }
}