using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Configuration;

namespace NovaCoreESDM.ViewModels.Ventas;

// =========================================================
// LIBERAR SUSCRIPCIONES
// =========================================================
//
// Se crea un VentasViewModel nuevo en cada inicio de sesión o cambio
// de caja. Los eventos estáticos lo mantendrían vivo (y reaccionando)
// para siempre; MainViewModel.Dispose llama a Liberar() al cerrar.
// =========================================================

public partial class VentasViewModel
{
    private bool _liberado;

    /// <summary>Quita las suscripciones a eventos estáticos. Se puede llamar varias veces.</summary>
    public void Liberar()
    {
        if (_liberado)
            return;

        _liberado = true;

        if (_alCambiarTeclado is not null)
            TecladoConfigurationService.Cambio -= _alCambiarTeclado;

        if (_alCambiarVistaVenta is not null)
            VistaVentaConfigurationService.Cambio -= _alCambiarVistaVenta;

        if (_alCambiarModoCaja is not null)
            PosSession.CambioModoCaja -= _alCambiarModoCaja;

        LiberarSuscripcionesAdicionales();
    }

    /// <summary>Gancho para otras partes de la clase (p. ej. SinConexion).</summary>
    partial void LiberarSuscripcionesAdicionales();
}
