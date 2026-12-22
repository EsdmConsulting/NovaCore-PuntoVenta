using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace NovaCoreESDM.ViewModels.Configuracion;

/// <summary>
/// Ancho del papel de la impresora (58 / 80 mm) y prueba del escáner.
/// </summary>
public partial class ConfiguracionViewModel
{
    // Letras por renglón: 80 mm (Fuente A) ≈ 42–48; 58 mm ≈ 32.
    public const int AnchoPapel80 = 42;
    public const int AnchoPapel58 = 32;

    private bool _cargandoPapel;

    [ObservableProperty]
    private bool papel80mm = true;

    [ObservableProperty]
    private bool papel58mm;

    [ObservableProperty]
    private string mensajePapel = string.Empty;


    /// <summary>Lee el ancho guardado (lo llama la vista al abrirse).</summary>
    public void CargarAnchoPapel()
    {
        _cargandoPapel = true;

        try
        {
            var es58 = _formatoConfiguracion.Obtener().AnchoCaracteres <= 36;
            Papel58mm = es58;
            Papel80mm = !es58;
            ImprimirEnviosEnCaja = _formatoConfiguracion.Obtener().ImprimirEnviosEnCaja;
            ImprimirOrdenSurtido = _formatoConfiguracion.Obtener().ImprimirOrdenSurtido;
            TecladoEstiloSan = NovaCoreESDM.Services.Configuration.TecladoConfigurationService.EsSan;
            VistaMostrador = NovaCoreESDM.Services.Configuration.VistaVentaConfigurationService.EsMostrador;
            CajaRapida = NovaCoreESDM.Services.Configuration.CajaRapidaConfigurationService.Habilitada;
        }
        finally
        {
            _cargandoPapel = false;
        }
    }

    /// <summary>Al cobrar un ticket enviado (F6): imprimir también la orden de surtido.</summary>
    [ObservableProperty]
    private bool imprimirOrdenSurtido;

    partial void OnImprimirOrdenSurtidoChanged(bool value)
    {
        if (_cargandoPapel)
            return;

        try
        {
            var formato = _formatoConfiguracion.Obtener();
            formato.ImprimirOrdenSurtido = value;
            _formatoConfiguracion.Guardar(formato);
            MensajePapel = value
                ? "Al cobrar, esta caja imprimirá también la orden de surtido."
                : "La orden de surtido ya no sale al cobrar; se imprime desde Reimpresión › Surtido.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar la opción: {ex.Message}";
        }
    }

    /// <summary>Caja que cobra: imprimir sola el pase de cada ticket enviado con F6.</summary>
    [ObservableProperty]
    private bool imprimirEnviosEnCaja = true;

    partial void OnImprimirEnviosEnCajaChanged(bool value)
    {
        if (_cargandoPapel)
            return;

        try
        {
            var formato = _formatoConfiguracion.Obtener();
            formato.ImprimirEnviosEnCaja = value;
            _formatoConfiguracion.Guardar(formato);
            MensajePapel = value
                ? "Esta caja imprimirá sola los tickets que le envíen."
                : "Esta caja ya no imprimirá sola los tickets que le envíen.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar la opción: {ex.Message}";
        }
    }

    /// <summary>
    /// «Caja rápida» en el menú de este equipo. Ahí se quitan productos sin
    /// motivo ni contraseña, por eso activarla pide un administrador.
    /// </summary>
    [ObservableProperty]
    private bool cajaRapida;

    private bool _revirtiendoCajaRapida;

    partial void OnCajaRapidaChanged(bool value)
    {
        if (_cargandoPapel || _revirtiendoCajaRapida)
            return;

        _ = CambiarCajaRapidaAsync(value);
    }

    private async System.Threading.Tasks.Task CambiarCajaRapidaAsync(bool activar)
    {
        try
        {
            if (activar)
            {
                var administrador =
                    SolicitarAutorizacionAdministradorAsync is null
                        ? null
                        : await SolicitarAutorizacionAdministradorAsync(
                            "Autorizar Caja rápida",
                            "En la Caja rápida se quitan productos sin motivo ni contraseña. " +
                            "Para activarla en este equipo se requiere la autorización de un administrador.");

                if (string.IsNullOrWhiteSpace(administrador))
                {
                    _revirtiendoCajaRapida = true;
                    CajaRapida = false;
                    _revirtiendoCajaRapida = false;
                    MensajePapel = "No se autorizó: la Caja rápida sigue apagada en este equipo.";
                    return;
                }

                // La autorización era solo para este paso: se cierra.
                try
                {
                    await _cancelaciones.CerrarAutorizacionAsync();
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Error cerrando autorización: {ex.Message}");
                }
            }

            NovaCoreESDM.Services.Configuration.CajaRapidaConfigurationService.Guardar(activar);

            MensajePapel = activar
                ? "Caja rápida activada: ya aparece en el menú de este equipo."
                : "Caja rápida desactivada en este equipo.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar la opción: {ex.Message}";
        }
    }

    /// <summary>Vista mostrador: el ticket en grande (monitor bajo el vidrio).</summary>
    [ObservableProperty]
    private bool vistaMostrador;

    partial void OnVistaMostradorChanged(bool value)
    {
        if (_cargandoPapel)
            return;

        try
        {
            NovaCoreESDM.Services.Configuration.VistaVentaConfigurationService.Guardar(value);

            MensajePapel = value
                ? "Vista mostrador activada: el ticket se verá en grande en este equipo."
                : "Este equipo vuelve a la vista normal de venta.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar la opción: {ex.Message}";
        }
    }

    /// <summary>Mapa de teclas del sistema anterior (SAN) en este equipo.</summary>
    [ObservableProperty]
    private bool tecladoEstiloSan;

    partial void OnTecladoEstiloSanChanged(bool value)
    {
        if (_cargandoPapel)
            return;

        try
        {
            NovaCoreESDM.Services.Configuration.TecladoConfigurationService.Guardar(
                value
                    ? NovaCoreESDM.Services.Configuration.TecladoConfigurationService.PerfilSan
                    : NovaCoreESDM.Services.Configuration.TecladoConfigurationService.PerfilNovaCore);

            MensajePapel = value
                ? "Teclado estilo SAN activado en este equipo (F1–F10, Supr, Esc)."
                : "Este equipo vuelve a usar las teclas de NovaCore.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar el teclado: {ex.Message}";
        }
    }

    partial void OnPapel80mmChanged(bool value)
    {
        if (value)
            GuardarAnchoPapel(AnchoPapel80, "80 mm");
    }

    partial void OnPapel58mmChanged(bool value)
    {
        if (value)
            GuardarAnchoPapel(AnchoPapel58, "58 mm");
    }

    private void GuardarAnchoPapel(int ancho, string texto)
    {
        if (_cargandoPapel)
            return;

        try
        {
            var formato = _formatoConfiguracion.Obtener();
            formato.AnchoCaracteres = ancho;
            _formatoConfiguracion.Guardar(formato);
            MensajePapel = $"Papel de {texto} guardado. Imprime una prueba para revisarlo.";
        }
        catch (Exception ex)
        {
            MensajePapel = $"No se pudo guardar el ancho del papel: {ex.Message}";
        }
    }


    // =========================================================
    // PRUEBA DEL ESCÁNER
    // =========================================================

    [ObservableProperty]
    private string resultadoEscaner = "Pon el cursor en el recuadro y escanea cualquier código.";

    /// <summary>null = sin prueba; true = lo reconoció; false = parece tecleado.</summary>
    [ObservableProperty]
    private bool? escanerReconocido;

    public void RegistrarPruebaEscaner(string codigo, double mayorEsperaMs, bool terminoConEnter, int limiteMs)
    {
        if (string.IsNullOrWhiteSpace(codigo))
            return;

        if (!terminoConEnter)
        {
            EscanerReconocido = false;
            ResultadoEscaner =
                $"Llegó «{codigo}» pero sin Enter al final. Configura el escáner para que mande Enter (sufijo CR) con el código del manual.";
            return;
        }

        if (codigo.Length >= 3 && mayorEsperaMs <= limiteMs)
        {
            EscanerReconocido = true;
            ResultadoEscaner =
                $"Escáner reconocido. Código «{codigo}» ({codigo.Length} caracteres, máx. {mayorEsperaMs:0} ms entre letras).";
            return;
        }

        EscanerReconocido = false;
        ResultadoEscaner = codigo.Length < 3
            ? $"Llegó «{codigo}»: es muy corto para tomarlo como código de barras."
            : $"Llegó «{codigo}», pero con {mayorEsperaMs:0} ms entre letras (el límite es {limiteMs} ms): en la venta se tomaría como si alguien lo tecleara. Si fue el escáner, es lento: revisa su configuración o usa uno con cable.";
    }
}
