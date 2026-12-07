using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Services.Cajas;

using CajaModel = NovaCoreESDM.Models.Caja.Caja;

namespace NovaCoreESDM.ViewModels.Caja;

/// <summary>
/// Asignar una caja a este equipo en dos pasos: primero la sucursal
/// (unidad operativa) y después sus cajas. En los dos hay buscador:
/// «BODEGA PUN» deja lo que tenga BODEGA y PUN (sin importar acentos ni
/// mayúsculas). Con una sola sucursal se pasa directo a sus cajas.
/// </summary>
public partial class SeleccionarCajaViewModel : ViewModelBase
{
    private readonly CajasService _cajasService;

    /// <summary>Todas las cajas que mandó el servidor.</summary>
    private List<CajaModel> _todas = new();

    /// <summary>Sucursales que se ven (ya filtradas por la búsqueda).</summary>
    public ObservableCollection<UnidadCajas> Unidades { get; } = new();

    /// <summary>Cajas de la sucursal elegida que se ven (ya filtradas).</summary>
    public ObservableCollection<CajaModel> Cajas { get; } = new();


    // =====================================================
    // SELECCIÓN
    // =====================================================

    [ObservableProperty]
    private UnidadCajas? _unidadSeleccionada;

    [ObservableProperty]
    private CajaModel? _cajaSeleccionada;

    /// <summary>Texto del buscador (sucursales en el paso 1, cajas en el 2).</summary>
    [ObservableProperty]
    private string _textoBusqueda = string.Empty;


    // =====================================================
    // MENSAJES Y CARGA
    // =====================================================

    [ObservableProperty]
    private string _mensajeError = string.Empty;

    [ObservableProperty]
    private bool _estaCargando;


    // =====================================================
    // PROPIEDADES CALCULADAS
    // =====================================================

    /// <summary>Paso 2: ya se eligió la sucursal.</summary>
    public bool EnPasoCajas => UnidadSeleccionada is not null;

    public bool EnPasoUnidades => !EnPasoCajas;

    /// <summary>«← Sucursales» solo si hay de dónde escoger.</summary>
    public bool PuedeVolver => EnPasoCajas && TotalUnidades > 1;

    public int TotalUnidades { get; private set; }

    public string Titulo =>
        EnPasoCajas ? "Selecciona una caja" : "Selecciona una sucursal";

    public string Subtitulo =>
        EnPasoCajas
            ? $"{UnidadSeleccionada!.Nombre} · elige una caja disponible para este equipo."
            : "Elige la sucursal (unidad operativa) donde está este equipo.";

    public string TextoConteo =>
        EnPasoCajas
            ? $"{Cajas.Count} {(Cajas.Count == 1 ? "caja" : "cajas")}"
            : $"{Unidades.Count} {(Unidades.Count == 1 ? "sucursal" : "sucursales")}";

    public string MarcaAguaBusqueda =>
        EnPasoCajas
            ? "Buscar caja por nombre, código o terminal…"
            : "Buscar sucursal, por ejemplo: BODEGA PUN";

    public bool PuedeContinuar =>
        CajaSeleccionada is not null &&
        !CajaSeleccionada.EnUso &&
        !EstaCargando;

    public bool TieneCajas => _todas.Count > 0;

    public bool NoTieneCajas =>
        !EstaCargando && _todas.Count == 0;

    /// <summary>Hay datos pero la búsqueda no encontró nada.</summary>
    public bool SinResultados =>
        !EstaCargando &&
        _todas.Count > 0 &&
        (EnPasoCajas ? Cajas.Count == 0 : Unidades.Count == 0);


    // =====================================================
    // EVENTO
    // =====================================================
    //
    // IMPORTANTE:
    //
    // Este evento únicamente se dispara DESPUÉS de que
    // el backend haya confirmado que la caja pudo ser
    // asignada correctamente.
    //
    // =====================================================

    public event Action<CajaModel>? CajaConfirmada;


    public SeleccionarCajaViewModel()
    {
        _cajasService = new CajasService();
    }


    // =====================================================
    // CAMBIOS
    // =====================================================

    partial void OnCajaSeleccionadaChanged(CajaModel? value)
    {
        MensajeError = string.Empty;

        if (value is not null && value.EnUso)
        {
            MensajeError =
                "Esta caja ya está siendo utilizada por otra terminal.";
        }

        OnPropertyChanged(nameof(PuedeContinuar));
    }


    partial void OnUnidadSeleccionadaChanged(UnidadCajas? value)
    {
        // Al cambiar de paso el buscador empieza vacío.
        _ignorarBusqueda = true;
        TextoBusqueda = string.Empty;
        _ignorarBusqueda = false;

        CajaSeleccionada = null;

        AplicarFiltro();
        NotificarPaso();
    }


    private bool _ignorarBusqueda;

    partial void OnTextoBusquedaChanged(string value)
    {
        if (!_ignorarBusqueda)
            AplicarFiltro();
    }


    partial void OnEstaCargandoChanged(bool value)
    {
        OnPropertyChanged(nameof(PuedeContinuar));
        OnPropertyChanged(nameof(NoTieneCajas));
        OnPropertyChanged(nameof(SinResultados));
    }


    private void NotificarPaso()
    {
        OnPropertyChanged(nameof(EnPasoCajas));
        OnPropertyChanged(nameof(EnPasoUnidades));
        OnPropertyChanged(nameof(PuedeVolver));
        OnPropertyChanged(nameof(Titulo));
        OnPropertyChanged(nameof(Subtitulo));
        OnPropertyChanged(nameof(TextoConteo));
        OnPropertyChanged(nameof(MarcaAguaBusqueda));
        OnPropertyChanged(nameof(SinResultados));
        OnPropertyChanged(nameof(TieneCajas));
        OnPropertyChanged(nameof(NoTieneCajas));
    }


    [RelayCommand]
    private void VolverAUnidades()
    {
        if (TotalUnidades <= 1)
            return;

        UnidadSeleccionada = null;
    }


    // =====================================================
    // FILTRO
    // =====================================================

    private void AplicarFiltro()
    {
        var palabras = Palabras(TextoBusqueda);

        if (UnidadSeleccionada is null)
        {
            var unidades = AgruparUnidades(_todas)
                .Where(u => Coincide(palabras, u.Nombre, u.Codigo, u.BodegasNombre))
                .ToList();

            Reemplazar(Unidades, unidades);
            Cajas.Clear();
        }
        else
        {
            var seleccionada = CajaSeleccionada?.Id;

            var cajas = _todas
                .Where(c => c.IdUnidadOperativa == UnidadSeleccionada.IdUnidadOperativa)
                .Where(c => Coincide(palabras, c.Nombre, c.Codigo, c.NumeroTerminal, c.BodegasNombre))
                // Disponibles primero.
                .OrderBy(c => c.EnUso)
                .ThenBy(c => c.Nombre, StringComparer.CurrentCultureIgnoreCase)
                .ToList();

            Reemplazar(Cajas, cajas);

            CajaSeleccionada = seleccionada is { } id
                ? Cajas.FirstOrDefault(c => c.Id == id)
                : null;
        }

        OnPropertyChanged(nameof(TextoConteo));
        OnPropertyChanged(nameof(SinResultados));
    }


    private static void Reemplazar<T>(ObservableCollection<T> destino, List<T> nuevos)
    {
        destino.Clear();

        foreach (var item in nuevos)
            destino.Add(item);
    }


    private static List<UnidadCajas> AgruparUnidades(IEnumerable<CajaModel> cajas) =>
        cajas
            .GroupBy(c => c.IdUnidadOperativa)
            .Select(g =>
            {
                var primera = g.First();

                return new UnidadCajas
                {
                    IdUnidadOperativa = g.Key,
                    Codigo = primera.UnidadCodigo,
                    Nombre = string.IsNullOrWhiteSpace(primera.UnidadNombre)
                        ? primera.UnidadCodigo
                        : primera.UnidadNombre,
                    BodegasNombre = primera.BodegasNombre,
                    TotalCajas = g.Count(),
                    Disponibles = g.Count(c => !c.EnUso)
                };
            })
            .OrderBy(u => u.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .ToList();


    /// <summary>Palabras de la búsqueda, sin acentos y en mayúsculas.</summary>
    private static string[] Palabras(string? texto) =>
        Normalizar(texto)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);


    /// <summary>Todas las palabras aparecen en alguno de los campos.</summary>
    private static bool Coincide(string[] palabras, params string?[] campos)
    {
        if (palabras.Length == 0)
            return true;

        var texto = Normalizar(string.Join(" ", campos.Where(c => !string.IsNullOrWhiteSpace(c))));

        return palabras.All(texto.Contains);
    }


    private static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto))
            return string.Empty;

        var descompuesto = texto.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(descompuesto.Length);

        foreach (var c in descompuesto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;

            // Guiones y similares cuentan como espacio («TIERRA-COLORADA»).
            sb.Append(char.IsLetterOrDigit(c) ? char.ToUpperInvariant(c) : ' ');
        }

        return sb.ToString();
    }


    // =====================================================
    // CARGAR CAJAS
    // =====================================================

    [RelayCommand]
    public async Task CargarCajasAsync()
    {
        if (_cargandoLista)
            return;

        await CargarListaAsync(silencioso: false);
    }


    /// <summary>
    /// Recarga automática (cada 30 s) o con F5 / «Actualizar»: trae cajas
    /// nuevas o liberadas sin cerrar el programa. En silencio no muestra la
    /// barra de carga ni borra la lista si el servidor no responde.
    /// </summary>
    public async Task ActualizarEnSegundoPlanAsync()
    {
        if (_cargandoLista || EstaCargando)
            return;

        await CargarListaAsync(silencioso: true);
    }


    private bool _cargandoLista;


    private async Task CargarListaAsync(bool silencioso, bool conservarMensaje = false)
    {
        _cargandoLista = true;

        if (!silencioso)
        {
            EstaCargando = true;

            if (!conservarMensaje)
                MensajeError = string.Empty;
        }

        var mensaje = MensajeError;

        try
        {
            var resultado =
                await _cajasService
                    .ObtenerCajasAsync();


            if (resultado.Res != 1)
            {
                if (!silencioso)
                {
                    _todas = new List<CajaModel>();
                    UnidadSeleccionada = null;
                    AplicarFiltro();

                    MensajeError =
                        string.IsNullOrWhiteSpace(
                            resultado.Msg)

                            ? "No fue posible consultar las cajas."

                            : resultado.Msg;
                }

                return;
            }


            // =================================================
            // TODAS LAS CAJAS
            // =================================================
            //
            // NO filtramos las cajas con EnUso = true: se ven en
            // rojo para que el usuario sepa que existen, pero no
            // se pueden utilizar.
            //
            // =================================================

            _todas = resultado.Data?.ToList() ?? new List<CajaModel>();

            var unidades = AgruparUnidades(_todas);

            TotalUnidades = unidades.Count;

            // Se conserva la sucursal elegida si sigue en la lista; con una
            // sola sucursal se pasa directo a sus cajas.
            var idUnidad = UnidadSeleccionada?.IdUnidadOperativa;

            var unidad =
                (idUnidad is { } id ? unidades.FirstOrDefault(u => u.IdUnidadOperativa == id) : null) ??
                (unidades.Count == 1 ? unidades[0] : null);

            if (unidad?.IdUnidadOperativa != UnidadSeleccionada?.IdUnidadOperativa)
            {
                UnidadSeleccionada = unidad;
            }
            else
            {
                // Misma sucursal (o ninguna): se refresca la lista con la búsqueda actual.
                AplicarFiltro();
                NotificarPaso();
            }

            if (conservarMensaje)
                MensajeError = mensaje;

            if (_todas.Count == 0)
            {
                MensajeError =
                    "No existen cajas configuradas.";
            }
            else if (silencioso &&
                     MensajeError == "No existen cajas configuradas.")
            {
                MensajeError = string.Empty;
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "ERROR CARGANDO CAJAS:");

            Console.WriteLine(ex);

            if (!silencioso)
            {
                MensajeError =
                    "No fue posible consultar las cajas.";
            }
        }
        finally
        {
            _cargandoLista = false;

            if (!silencioso)
                EstaCargando = false;

            NotificarPaso();
        }
    }


    // =====================================================
    // CONFIRMAR CAJA
    // =====================================================
    //
    // 1. Validar selección y que no esté ocupada.
    // 2. Solicitar asignación al backend (en_uso = TRUE).
    // 3. Solamente si responde correctamente: CajaConfirmada.
    //
    // =====================================================

    [RelayCommand]
    private async Task ConfirmarCajaAsync()
    {
        MensajeError =
            string.Empty;

        if (CajaSeleccionada is null)
        {
            MensajeError =
                "Selecciona una caja para continuar.";

            return;
        }

        // La validación definitiva sigue estando en PHP.
        if (CajaSeleccionada.EnUso)
        {
            MensajeError =
                "Esta caja ya está siendo utilizada por otra terminal.";

            return;
        }


        EstaCargando = true;

        var rechazada = false;

        try
        {
            var resultado =
                await _cajasService
                    .AsignarCajaAsync(
                        CajaSeleccionada.Id);


            if (resultado.Res != 1)
            {
                MensajeError =
                    string.IsNullOrWhiteSpace(
                        resultado.Msg)

                        ? "No fue posible asignar la caja."

                        : resultado.Msg;

                // Otra computadora pudo tomarla unos segundos antes:
                // se vuelve a consultar.
                rechazada = true;

                return;
            }


            // Preferimos la caja devuelta por PHP (estado definitivo).
            var cajaConfirmada =
                resultado.Data ??
                CajaSeleccionada;

            cajaConfirmada.EnUso =
                true;

            // guardar terminal-config.json → cerrar → continuar al POS
            CajaConfirmada?.Invoke(
                cajaConfirmada);
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                "ERROR CONFIRMANDO CAJA:");

            Console.WriteLine(ex);

            MensajeError =
                "Ocurrió un error al asignar la caja.";
        }
        finally
        {
            EstaCargando = false;
        }

        if (rechazada)
        {
            // Quitar la selección borra el mensaje: se guarda y se repone.
            var motivo = MensajeError;
            CajaSeleccionada = null;
            MensajeError = motivo;

            await CargarListaAsync(silencioso: false, conservarMensaje: true);
        }
    }
}


/// <summary>Sucursal (unidad operativa) con sus cajas, para el paso 1.</summary>
public sealed class UnidadCajas
{
    public int IdUnidadOperativa { get; init; }

    public string Codigo { get; init; } = string.Empty;

    public string Nombre { get; init; } = string.Empty;

    public string BodegasNombre { get; init; } = string.Empty;

    public int TotalCajas { get; init; }

    public int Disponibles { get; init; }

    public bool TieneDisponibles => Disponibles > 0;

    public string TextoCajas =>
        $"{Disponibles} de {TotalCajas} {(TotalCajas == 1 ? "caja disponible" : "cajas disponibles")}";
}
