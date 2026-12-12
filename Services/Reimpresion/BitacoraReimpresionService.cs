using System;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Api;

namespace NovaCoreESDM.Services.Reimpresion;

/// <summary>
/// Bitácora central de reimpresiones (POST api/pos/reimpresiones).
/// Si el servidor todavía no la tiene o no hay internet, no detiene la
/// reimpresión: la bitácora local de la caja sigue guardándose.
/// </summary>
public class BitacoraReimpresionService
{
    public const string TipoCliente = "cliente";
    public const string TipoSurtido = "surtido";

    private static readonly JsonSerializerOptions Opciones = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };


    private sealed class Registro
    {
        [JsonPropertyName("id_venta")] public int IdVenta { get; set; }
        [JsonPropertyName("folio")] public string Folio { get; set; } = string.Empty;
        [JsonPropertyName("tipo")] public string Tipo { get; set; } = TipoCliente;
        [JsonPropertyName("id_caja")] public int IdCaja { get; set; }
        [JsonPropertyName("id_turno")] public int IdTurno { get; set; }
        [JsonPropertyName("autorizado_por")] public string AutorizadoPor { get; set; } = string.Empty;

        [JsonPropertyName("id_usuario_autoriza")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? IdUsuarioAutoriza { get; set; }

        [JsonPropertyName("impreso")] public bool Impreso { get; set; }
    }


    private sealed class Respuesta
    {
        [JsonPropertyName("res")] public int Res { get; set; }
        [JsonPropertyName("data")] public DatosRespuesta? Data { get; set; }
    }


    private sealed class DatosRespuesta
    {
        [JsonPropertyName("veces")] public int Veces { get; set; }
    }


    /// <summary>Registra la reimpresión. Regresa cuántas lleva esa venta y tipo (0 si no se pudo saber).</summary>
    public async Task<int> RegistrarAsync(
        int idVenta,
        string folio,
        string tipo,
        string autorizadoPor,
        bool impreso,
        int? idUsuarioAutoriza = null)
    {
        try
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(10));

            using var response = await ApiClient.Http.PostAsJsonAsync(
                "api/pos/reimpresiones",
                new Registro
                {
                    IdVenta = idVenta,
                    Folio = folio,
                    Tipo = tipo,
                    IdCaja = PosSession.IdCaja,
                    IdTurno = PosSession.IdTurno,
                    AutorizadoPor = autorizadoPor,
                    IdUsuarioAutoriza = idUsuarioAutoriza,
                    Impreso = impreso
                },
                limite.Token);

            var contenido = await response.Content.ReadAsStringAsync(limite.Token);
            Console.WriteLine($"RESPUESTA API REIMPRESIONES ({(int)response.StatusCode}): {contenido}");

            var inicio = contenido.IndexOf('{');
            if (inicio < 0)
                return 0;

            var respuesta = JsonSerializer.Deserialize<Respuesta>(contenido[inicio..], Opciones);
            return respuesta?.Res == 1 ? respuesta.Data?.Veces ?? 0 : 0;
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or JsonException)
        {
            Console.WriteLine($"No se pudo registrar la reimpresión en el servidor: {ex.Message}");
            return 0;
        }
    }
}
