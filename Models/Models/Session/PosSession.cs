namespace NovaCoreESDM.Models.Session;

public static class PosSession
{
    // =========================================================
    // USUARIO
    // =========================================================

    public static int IdUsuario { get; set; }

    public static string NombreUsuario { get; set; }
        = string.Empty;

    public static string Usuario { get; set; }
        = string.Empty;

    public static int IdRol { get; set; }

    public static string Rol { get; set; }
        = string.Empty;

    public static bool EsAdministrador { get; set; }

    public static bool EsCajero { get; set; }


    // =========================================================
    // OPERACIÓN
    // =========================================================

    public static int IdEmpresa { get; set; }

    public static int IdUnidadOperativa { get; set; }

    public static int IdCaja { get; set; }

    public static int IdTurno { get; set; }

    public static string CodigoCaja { get; set; }
        = string.Empty;

    public static string NombreCaja { get; set; }
        = string.Empty;

    // Bodega(s) de donde esta caja toma sus productos.
    public static string NombreBodegas { get; set; }
        = string.Empty;


    /// <summary>
    /// La caja solo vende: no cobra, envía el ticket a otra caja de la
    /// sucursal. Viene de la plataforma (api/pos/cajas, campo solo_vende).
    /// </summary>
    public static bool CajaSoloVende
    {
        get => _cajaSoloVende;
        set
        {
            if (_cajaSoloVende == value)
                return;

            _cajaSoloVende = value;
            CambioModoCaja?.Invoke();
        }
    }

    private static bool _cajaSoloVende;

    /// <summary>Cambió CajaSoloVende (la pantalla de ventas cambia COBRAR por «Enviar a cobro»).</summary>
    public static event System.Action? CambioModoCaja;


    public static bool TieneTurnoActivo =>
        IdTurno > 0;


    public static bool TieneUsuarioActivo =>
        IdUsuario > 0;


    public static void LimpiarTurno()
    {
        IdTurno = 0;
    }


    // Limpia únicamente el contexto operativo de la caja actual.
    // Conserva la sesión del usuario autenticado para permitir
    // seleccionar otra caja sin volver a iniciar sesión.
    public static void LimpiarContextoCaja()
    {
        IdEmpresa = 0;
        IdUnidadOperativa = 0;
        IdCaja = 0;
        IdTurno = 0;
        CodigoCaja = string.Empty;
        NombreCaja = string.Empty;
        NombreBodegas = string.Empty;
        CajaSoloVende = false;
    }


    public static void LimpiarSesion()
    {
        IdUsuario = 0;
        NombreUsuario = string.Empty;
        Usuario = string.Empty;
        IdRol = 0;
        Rol = string.Empty;

        EsAdministrador = false;
        EsCajero = false;

        IdTurno = 0;
    }
}