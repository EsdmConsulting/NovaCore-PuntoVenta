using System.Collections.ObjectModel;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Retiros;
using NovaCoreESDM.Models.Session;

namespace NovaCoreESDM.ViewModels.Retiros;

/// <summary>
/// «Retiros del turno»: lista de los retiros del turno abierto con Reimprimir (GET api/pos/retiros?id_turno=) y
/// reimpresión de cualquier retiro por su folio, también de turnos cerrados (GET api/pos/retiros/{id}; el servidor
/// solo lo entrega al cajero de ese turno o a un supervisor). Se imprimen los mismos 2 vales que al registrar.
/// </summary>
public partial class RetiroEfectivoViewModel
{
    public ObservableCollection<RetiroRegistrado> RetirosTurno { get; } = new();

    public bool HayRetirosTurno => RetirosTurno.Count > 0;

    public string TextoTotalRetirosTurno =>
        $"{RetirosTurno.Count} retiro(s) · ${RetirosTurno.Sum(r => r.Monto):N2}";

    [ObservableProperty]
    private string textoEstadoRetirosTurno = string.Empty;

    [ObservableProperty]
    private string folioReimprimir = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayRetiroEncontrado))]
    private RetiroRegistrado? retiroEncontrado;

    [ObservableProperty]
    private string mensajeReimpresion = string.Empty;

    [ObservableProperty]
    private bool buscandoRetiro;

    public bool HayRetiroEncontrado => RetiroEncontrado is not null;


    [RelayCommand]
    public async Task CargarRetirosTurnoAsync()
    {
        if (!PosSession.TieneTurnoActivo)
        {
            RetirosTurno.Clear();
            TextoEstadoRetirosTurno = "Sin turno abierto.";
            NotificarRetirosTurno();
            return;
        }

        var r = await _servicio.DelTurnoAsync(PosSession.IdTurno);
        RetirosTurno.Clear();
        if (r.Ok)
            foreach (var retiro in (r.Data ?? new()).OrderByDescending(x => x.IdRetiro))
                RetirosTurno.Add(retiro);

        TextoEstadoRetirosTurno = !r.Ok
            ? r.Msg ?? "No se pudieron consultar los retiros del turno."
            : RetirosTurno.Count == 0 ? "Todavía no hay retiros en este turno." : string.Empty;
        NotificarRetirosTurno();
    }


    private void NotificarRetirosTurno()
    {
        OnPropertyChanged(nameof(HayRetirosTurno));
        OnPropertyChanged(nameof(TextoTotalRetirosTurno));
    }


    [RelayCommand]
    private async Task ReimprimirDelTurnoAsync(RetiroRegistrado? retiro)
    {
        if (retiro is null || Imprimir is null)
            return;

        // La lista puede no traer todo lo del vale: se pide el detalle completo y, si falla, se imprime lo que hay.
        var detalle = await _servicio.DetalleAsync(retiro.IdRetiro);
        var aImprimir = detalle.Ok && detalle.Data is not null ? detalle.Data : retiro;
        aImprimir.Cajero ??= retiro.Cajero;

        TextoEstadoRetirosTurno = await Imprimir(aImprimir)
            ? $"Se reimprimieron los vales del {aImprimir.TextoFolio}."
            : $"No se pudieron imprimir los vales del {aImprimir.TextoFolio}. Revisa la impresora.";
    }


    /// <summary>Busca un retiro por folio (RET-00026 o 26), aunque sea de un turno cerrado.</summary>
    [RelayCommand]
    private async Task BuscarRetiroAsync()
    {
        RetiroEncontrado = null;
        MensajeReimpresion = string.Empty;

        var id = LeerIdRetiro(FolioReimprimir);
        if (id is null)
        {
            MensajeReimpresion = "Escribe el folio del retiro, por ejemplo RET-00026.";
            return;
        }

        BuscandoRetiro = true;
        try
        {
            var r = await _servicio.DetalleAsync(id.Value);
            if (!r.Ok || r.Data is null)
            {
                MensajeReimpresion = r.Msg ?? $"No se encontró el retiro RET-{id:00000}.";
                return;
            }

            RetiroEncontrado = r.Data;
        }
        finally
        {
            BuscandoRetiro = false;
        }
    }


    [RelayCommand]
    private async Task ReimprimirEncontradoAsync()
    {
        if (RetiroEncontrado is null || Imprimir is null)
            return;

        MensajeReimpresion = await Imprimir(RetiroEncontrado)
            ? $"Se reimprimieron los vales del {RetiroEncontrado.TextoFolio}."
            : $"No se pudieron imprimir los vales del {RetiroEncontrado.TextoFolio}. Revisa la impresora.";
    }


    private void LimpiarReimpresion()
    {
        FolioReimprimir = string.Empty;
        RetiroEncontrado = null;
        MensajeReimpresion = string.Empty;
    }


    private static int? LeerIdRetiro(string texto)
    {
        var m = Regex.Match(texto ?? string.Empty, @"(\d+)\s*$");
        return m.Success && int.TryParse(m.Groups[1].Value, out var id) && id > 0 ? id : null;
    }
}
