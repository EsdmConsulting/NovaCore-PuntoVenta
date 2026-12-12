using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NovaCoreESDM.Services.Configuration;
using NovaCoreESDM.ViewModels;

namespace NovaCoreESDM.Services.Auth;

/// <summary>
/// Quienes pueden autorizar (administrador, gerente o supervisor operativo)
/// de la caja de este equipo, para sugerir el nombre mientras se escribe.
/// Sale de la misma lista del inicio de sesión (con copia sin internet).
/// </summary>
public static class SupervisoresService
{
    /// <summary>1 ADMINISTRADOR · 2 GERENTE · 8 SUPERVISOR OPERATIVO.</summary>
    private static readonly HashSet<int> RolesQueAutorizan = new() { 1, 2, 8 };

    private static IReadOnlyList<UsuarioCatalogoItem>? _cache;
    private static DateTime _leido;
    private static Task<IReadOnlyList<UsuarioCatalogoItem>>? _cargando;


    public static Task<IReadOnlyList<UsuarioCatalogoItem>> ObtenerAsync()
    {
        // Se vuelve a pedir cada 10 minutos (altas y bajas de supervisores).
        if (_cache is not null && DateTime.Now - _leido < TimeSpan.FromMinutes(10))
            return Task.FromResult(_cache);

        return _cargando ??= CargarAsync();
    }


    private static async Task<IReadOnlyList<UsuarioCatalogoItem>> CargarAsync()
    {
        try
        {
            var configuracion = await new TerminalConfigurationService().ObtenerConfiguracionAsync();
            if (configuracion is null || string.IsNullOrWhiteSpace(configuracion.UuidCaja))
                return _cache ?? Array.Empty<UsuarioCatalogoItem>();

            var r = await UsuariosCajaService.ObtenerAsync(configuracion.UuidCaja);
            if (r.Res != 1 || r.Data is null)
                return _cache ?? Array.Empty<UsuarioCatalogoItem>();

            _cache = r.Data.Usuarios
                .Where(u => !string.IsNullOrWhiteSpace(u.Usuario) && (u.EsAdministrador || RolesQueAutorizan.Contains(u.IdRol)))
                .Select(u => new UsuarioCatalogoItem(u))
                .OrderBy(u => u.Nombre)
                .ToList();
            _leido = DateTime.Now;
            return _cache;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"No se pudo cargar la lista de supervisores: {ex.Message}");
            return _cache ?? Array.Empty<UsuarioCatalogoItem>();
        }
        finally
        {
            _cargando = null;
        }
    }
}
