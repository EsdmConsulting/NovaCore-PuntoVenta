using System;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Productos;

namespace NovaCoreESDM.ViewModels.Ventas;

public partial class SeleccionarPresentacionViewModel : ViewModelBase
{
    public ProductoCatalogo Producto { get; }

    public ObservableCollection<PresentacionVentaItem> Presentaciones { get; }
        = new();


    [ObservableProperty]
    private PresentacionVentaItem? _presentacionSeleccionada;


    [ObservableProperty]
    private string _mensajeError =
        string.Empty;


    public bool PuedeAgregar =>
        PresentacionSeleccionada is not null;


    public event Action<PresentacionVentaItem>?
        PresentacionConfirmada;


    public SeleccionarPresentacionViewModel(
        ProductoCatalogo producto,
        string unidadCodigo,
        int idPresentacionExcluida = 0,
        string? tipoPrecioRenglon = null)
    {
        Producto =
            producto;

        _tipoPrecioRenglon =
            tipoPrecioRenglon;

        CargarPresentaciones(
            unidadCodigo,
            idPresentacionExcluida);
    }


    /// <summary>Al cambiar presentación: el tipo de precio que ya tiene el renglón.</summary>
    private readonly string? _tipoPrecioRenglon;


    // =========================================================
    // CARGAR PRESENTACIONES
    // =========================================================

    private void CargarPresentaciones(
        string unidadCodigo,
        int idPresentacionExcluida)
    {
        Presentaciones.Clear();


        foreach (
            var presentacion
            in Producto.Presentaciones
                .Where(p =>
                    p.Estatus != 3 &&
                    // Cambiar presentación: no se lista la que ya tiene el renglón.
                    p.Id != idPresentacionExcluida)
        )
        {
            /*
             * IMPORTANTE:
             *
             * Ya NO buscamos MENUDEO.
             *
             * Ya NO utilizamos:
             *
             * producto.Disponibilidad.PrecioMenudeo
             *
             * como respaldo.
             *
             * El precio comercial real será resuelto por
             * detalle.php cuando el usuario agregue la
             * presentación al carrito.
             *
             * Aquí solamente buscamos un valor visual
             * provisional si existe algún precio activo.
             *
             * Este valor NO determina el precio final.
             */


            // Precio que realmente se cobrará al agregarla (misma regla que
            // el servidor), no el más bajo de todas las listas.
            var aplicable =
                PrecioAplicable.Resolver(
                    presentacion,
                    _tipoPrecioRenglon);

            var otros =
                PrecioAplicable.Otros(
                    presentacion,
                    aplicable?.Tipo);


            Presentaciones.Add(
                new PresentacionVentaItem
                {
                    IdPresentacion =
                        presentacion.Id,

                    NombrePresentacion =
                        presentacion.NombrePresentacion,

                    UnidadMedida =
                        presentacion.UnidadMedida,

                    FactorConversion =
                        presentacion.FactorConversion,

                    CodigoBarras =
                        presentacion.CodigoBarras,

                    EsBase =
                        presentacion.EsBase,

                    Precio =
                        aplicable?.Precio ?? 0m,

                    TipoPrecio =
                        aplicable?.Tipo ?? string.Empty,

                    TextoOtrosPrecios =
                        otros.Count == 0
                            ? string.Empty
                            : "Otros: " + string.Join(
                                " · ",
                                otros.Select(o => $"{PrecioAplicable.NombreTipo(o.Tipo)} ${o.Precio:N2}")),

                    /*
                     * Permitimos seleccionar la presentación.
                     *
                     * La validación definitiva del precio
                     * corresponde al backend.
                     */
                    TienePrecio =
                        true
                });
        }
    }


    // =========================================================
    // PRESENTACIÓN SELECCIONADA
    // =========================================================

    partial void OnPresentacionSeleccionadaChanged(
        PresentacionVentaItem? value)
    {
        MensajeError =
            string.Empty;


        OnPropertyChanged(
            nameof(PuedeAgregar));
    }


    // =========================================================
    // CONFIRMAR
    // =========================================================

    [RelayCommand]
    private void Confirmar()
    {
        MensajeError =
            string.Empty;


        if (PresentacionSeleccionada is null)
        {
            MensajeError =
                "Selecciona una presentación.";

            return;
        }


        /*
         * Ya NO rechazamos localmente una presentación
         * solamente porque el catálogo visual no encontró
         * un precio determinado.
         *
         * detalle.php será quien valide:
         *
         * - reglas activas;
         * - nivel base;
         * - precio vigente;
         * - configuración completa.
         */


        PresentacionConfirmada?.Invoke(
            PresentacionSeleccionada);
    }
}


// =========================================================
// ITEM VISUAL DE PRESENTACIÓN
// =========================================================

public partial class PresentacionVentaItem : ObservableObject
{
    public int IdPresentacion { get; set; }


    public string NombrePresentacion { get; set; }
        = string.Empty;


    public string UnidadMedida { get; set; }
        = string.Empty;


    public decimal FactorConversion { get; set; }


    public string CodigoBarras { get; set; }
        = string.Empty;


    public bool EsBase { get; set; }


    /*
     * Precio provisional para mostrar en el selector.
     *
     * El precio definitivo de la venta se guarda en:
     *
     * DetalleVenta.PrecioUnitario
     *
     * después de que responde detalle.php.
     */
    public decimal Precio { get; set; }

    /// <summary>Tipo de precio con el que entra (MENUDEO, el predeterminado…).</summary>
    public string TipoPrecio { get; set; }
        = string.Empty;

    /// <summary>«Otros: Mayoreo $3,350.00 · Bodegas $2,703.20» (vacío si no hay).</summary>
    public string TextoOtrosPrecios { get; set; }
        = string.Empty;

    public bool TieneOtrosPrecios =>
        TextoOtrosPrecios.Length > 0;


    /*
     * Se conserva para no romper los bindings actuales.
     *
     * Por ahora una presentación activa puede continuar
     * al backend y éste realiza la validación real.
     */
    public bool TienePrecio { get; set; }


    /// <summary>
    /// Cantidad real capturada en la ventana de peso (KG / GRA).
    /// 0 = no aplica (unidad normal).
    /// </summary>
    public decimal CantidadPeso { get; set; }


    // Solo para la vista: el catálogo trae un precio que se puede mostrar.
    public bool TienePrecioVisual =>
        Precio > 0;


    public string TextoPrecio =>
        Precio > 0
            ? string.IsNullOrWhiteSpace(TipoPrecio)
                ? $"${Precio:N2}"
                : $"${Precio:N2} · {PrecioAplicable.NombreTipo(TipoPrecio)}"
            : "Sin precio · se captura al agregar";
}