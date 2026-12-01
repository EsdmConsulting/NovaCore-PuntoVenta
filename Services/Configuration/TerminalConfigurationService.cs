using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Configuration;

namespace NovaCoreESDM.Services.Configuration;

public class TerminalConfigurationService
{
    private readonly string _directorioConfiguracion;
    private readonly string _archivoConfiguracion;

    public TerminalConfigurationService()
    {
        var localAppData =
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData
            );

        // Misma carpeta que el resto de los datos (por ambiente).
        _directorioConfiguracion =
            PrinterConfigurationService.DirectorioDatos;

        _archivoConfiguracion =
            Path.Combine(
                _directorioConfiguracion,
                "terminal-config.json"
            );
        
        Console.WriteLine("====================================");
        Console.WriteLine("RUTA CONFIG POS:");
        Console.WriteLine(_archivoConfiguracion);
        Console.WriteLine("====================================");
        
    }

    public bool ExisteConfiguracion()
    {
        return File.Exists(
            _archivoConfiguracion
        );
    }

    public async Task<TerminalConfiguration?>
        ObtenerConfiguracionAsync()
    {
        if (!ExisteConfiguracion())
            return null;

        try
        {
            var json =
                await File.ReadAllTextAsync(
                    _archivoConfiguracion
                );

            return JsonSerializer
                .Deserialize<TerminalConfiguration>(
                    json
                );
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Nombre de la unidad operativa de esta caja. Si la configuración
    /// guardada no lo tiene (caja asignada con una versión anterior), lo
    /// consulta en el servidor y lo guarda. Sin conexión devuelve vacío.
    /// </summary>
    public async Task<string> ObtenerNombreUnidadAsync()
    {
        var configuracion = await ObtenerConfiguracionAsync();

        if (configuracion is null)
            return string.Empty;

        // Ya completa: nombre de unidad y bodegas consultadas alguna vez.
        if (!string.IsNullOrWhiteSpace(configuracion.UnidadNombre) &&
            configuracion.BodegasNombre is not null)
        {
            return configuracion.UnidadNombre;
        }

        try
        {
            var respuesta =
                await new NovaCoreESDM.Services.Cajas.CajasService()
                    .ObtenerCajasAsync(configuracion.IdUnidadOperativa);

            var caja = respuesta.Data?
                .Find(c => c.Id == configuracion.IdCaja);

            if (caja is null)
                return configuracion.UnidadNombre;

            if (!string.IsNullOrWhiteSpace(caja.UnidadNombre))
                configuracion.UnidadNombre = caja.UnidadNombre;

            if (string.IsNullOrWhiteSpace(configuracion.UnidadCodigo))
                configuracion.UnidadCodigo = caja.UnidadCodigo;

            configuracion.BodegasNombre = caja.BodegasNombre ?? string.Empty;

            await GuardarConfiguracionAsync(configuracion);

            return configuracion.UnidadNombre;
        }
        catch
        {
            // Sin conexión: se intenta de nuevo en el siguiente inicio.
            return configuracion.UnidadNombre;
        }
    }

    /// <summary>
    /// Texto de origen para el ticket: la(s) bodega(s) de donde toma
    /// productos esta caja; si no se conocen, el nombre de la unidad.
    /// </summary>
    public async Task<string> ObtenerOrigenTicketAsync()
    {
        await ObtenerNombreUnidadAsync();

        var configuracion = await ObtenerConfiguracionAsync();

        if (configuracion is null)
            return string.Empty;

        return !string.IsNullOrWhiteSpace(configuracion.BodegasNombre)
            ? configuracion.BodegasNombre
            : configuracion.UnidadNombre ?? string.Empty;
    }

    public async Task GuardarConfiguracionAsync(
        TerminalConfiguration configuracion)
    {
        Directory.CreateDirectory(
            _directorioConfiguracion
        );

        var options =
            new JsonSerializerOptions
            {
                WriteIndented = true
            };

        var json =
            JsonSerializer.Serialize(
                configuracion,
                options
            );

        await File.WriteAllTextAsync(
            _archivoConfiguracion,
            json
        );
    }


    // =========================================================
    // GUARDAR TURNO ACTIVO
    // =========================================================

    public async Task GuardarTurnoActivoAsync(
        int idTurno)
    {
        var configuracion =
            await ObtenerConfiguracionAsync();

        if (configuracion is null)
            return;

        configuracion.IdTurnoActivo =
            idTurno;

        await GuardarConfiguracionAsync(
            configuracion
        );
    }


    // =========================================================
    // LIMPIAR TURNO ACTIVO
    // =========================================================

    public async Task LimpiarTurnoActivoAsync()
    {
        var configuracion =
            await ObtenerConfiguracionAsync();

        if (configuracion is null)
            return;

        configuracion.IdTurnoActivo =
            null;

        await GuardarConfiguracionAsync(
            configuracion
        );
    }


    public void EliminarConfiguracion()
    {
        if (File.Exists(
            _archivoConfiguracion))
        {
            File.Delete(
                _archivoConfiguracion
            );
        }
    }

    public string ObtenerRutaConfiguracion()
    {
        return _archivoConfiguracion;
    }
}