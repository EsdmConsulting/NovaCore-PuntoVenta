using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

using Avalonia.Media.Imaging;

using NovaCoreESDM.Services.Api;


namespace NovaCoreESDM.Services.Productos;


/// <summary>
/// Fotos de los productos del catálogo.
///
/// 1.3.6: la foto se decodifica fuera de la pantalla (Task.Run) y reducida al
/// tamaño de la tarjeta (las tarjetas miden ~200×112), en lugar de la foto
/// completa en la pantalla. Además se guarda en memoria por dirección: al
/// volver a «Nueva venta» o al recargar el catálogo no se descarga ni se
/// decodifica otra vez.
/// </summary>
public class ProductoImagenService
{
    /// <summary>Ancho al que se reduce la foto (con margen para pantallas con zoom).</summary>
    private const int AnchoMaximo = 320;

    private static readonly TimeSpan LimiteDescarga = TimeSpan.FromSeconds(15);

    // Caché LRU acotada: antes crecía sin límite con todo el catálogo.
    // Al sacar una foto NO se llama a Dispose: puede seguir mostrándose en
    // una tarjeta; solo se suelta la referencia y la libera el GC.
    private const int MaximoEnCache = 300;

    private static readonly object CandadoCache = new();

    private static readonly Dictionary<string, LinkedListNode<(string Clave, Bitmap Imagen)>> Cache = new();

    private static readonly LinkedList<(string Clave, Bitmap Imagen)> UsoReciente = new();


    public static bool EstaEnCache(Uri? imagenUrl)
    {
        if (imagenUrl is null)
            return false;

        lock (CandadoCache)
            return Cache.ContainsKey(imagenUrl.AbsoluteUri);
    }


    private static bool TryObtener(string clave, out Bitmap imagen)
    {
        lock (CandadoCache)
        {
            if (Cache.TryGetValue(clave, out var nodo))
            {
                UsoReciente.Remove(nodo);
                UsoReciente.AddFirst(nodo);
                imagen = nodo.Value.Imagen;
                return true;
            }
        }

        imagen = null!;
        return false;
    }


    private static Bitmap Guardar(string clave, Bitmap imagen)
    {
        lock (CandadoCache)
        {
            // Otra carga simultánea ya la guardó: se usa esa.
            if (Cache.TryGetValue(clave, out var existente))
            {
                UsoReciente.Remove(existente);
                UsoReciente.AddFirst(existente);
                return existente.Value.Imagen;
            }

            Cache[clave] = UsoReciente.AddFirst((clave, imagen));

            while (Cache.Count > MaximoEnCache && UsoReciente.Last is { } viejo)
            {
                UsoReciente.RemoveLast();
                Cache.Remove(viejo.Value.Clave);
            }

            return imagen;
        }
    }


    public async Task<Bitmap?> CargarImagenAsync(
        Uri? imagenUrl,
        CancellationToken cancelacion = default)
    {
        if (imagenUrl is null)
            return null;

        var clave = imagenUrl.AbsoluteUri;

        if (TryObtener(clave, out var guardada))
            return guardada;


        try
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
            limite.CancelAfter(LimiteDescarga);

            using var response =
                await ApiClient.Http
                    .GetAsync(
                        imagenUrl,
                        limite.Token
                    )
                    .ConfigureAwait(false);


            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine(
                    $"Imagen no disponible: {imagenUrl} - {(int)response.StatusCode}");

                return null;
            }


            var bytes =
                await response.Content
                    .ReadAsByteArrayAsync(limite.Token)
                    .ConfigureAwait(false);


            if (bytes.Length == 0)
                return null;


            // Decodificar (lo pesado) fuera de la pantalla y ya reducida.
            var bitmap = await Task.Run(() =>
            {
                using var stream = new MemoryStream(bytes);
                return Bitmap.DecodeToWidth(stream, AnchoMaximo, BitmapInterpolationMode.MediumQuality);
            }, limite.Token).ConfigureAwait(false);

            return Guardar(clave, bitmap);
        }
        catch (OperationCanceledException) when (cancelacion.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            Console.WriteLine(
                $"No fue posible cargar imagen {imagenUrl}: {ex.Message}");

            return null;
        }
    }
}
