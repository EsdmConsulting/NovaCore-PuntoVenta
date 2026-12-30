using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Models.Transferencias;
using NovaCoreESDM.Services.Transferencias;

namespace NovaCoreESDM.ViewModels.Transferencias;

/// <summary>
/// Transferencias entre bodegas (F3): Enviar · Recibir · Del día.
/// Enviar descuenta de la bodega de esta caja y suma al instante en el
/// destino; lo autoriza un supervisor con usuario y contraseña.
/// </summary>
public partial class TransferenciasViewModel : ViewModelBase
{
    private readonly TransferenciasService _servicio = new();
    private CancellationTokenSource? _busqueda;
    private string _uuid = Guid.NewGuid().ToString();

    // Se envió y no llegó respuesta definitiva: pudo quedar registrada. Se
    // conserva el mismo identificador aunque cambien los renglones o el
    // destino, para que el servidor no la registre dos veces.
    private bool _envioSinConfirmar;

    private void RenovarOperacion()
    {
        if (!_envioSinConfirmar)
            _uuid = Guid.NewGuid().ToString();
    }

    public Func<Transferencia, Task<bool>>? ImprimirTransferencia { get; set; }
    public Func<CierreTransferencias, Task<bool>>? ImprimirCierre { get; set; }
    public Action? EnfocarBusqueda { get; set; }
    public Action? EnfocarCantidad { get; set; }

    /// <summary>0 Enviar · 1 Recibir · 2 Del día.</summary>
    [ObservableProperty]
    private int pestana;

    [ObservableProperty]
    private string mensajeError = string.Empty;

    [ObservableProperty]
    private string mensajeInfo = string.Empty;

    [ObservableProperty]
    private bool estaCargando;


    // ===================== Contexto =====================

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TextoOrigen), nameof(PuedeTransferir), nameof(NoPuedeTransferir))]
    private ContextoTransferencias? contexto;

    public ObservableCollection<UnidadInventario> Destinos { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EsEntreEmpresas))]
    private UnidadInventario? destino;

    public string TextoOrigen => Contexto?.BodegaOrigen?.Texto ?? "Consultando…";
    public bool PuedeTransferir => Contexto?.PermiteTransferir == true;
    public bool NoPuedeTransferir => Contexto is not null && !Contexto.PermiteTransferir;
    public bool EsEntreEmpresas => Destino?.EntreEmpresas == true;


    public async Task IniciarAsync()
    {
        MensajeError = string.Empty;
        var r = await _servicio.ContextoAsync();

        if (!r.Ok || r.Data is null)
        {
            MensajeError = r.Msg ?? "No fue posible consultar las bodegas.";
            return;
        }

        Contexto = r.Data;
        Destinos.Clear();
        foreach (var d in r.Data.Destinos)
            Destinos.Add(d);

        await CargarDiaAsync();
        EnfocarBusqueda?.Invoke();
    }


    // ===================== ENVIAR =====================

    [ObservableProperty]
    private string textoBusqueda = string.Empty;

    public ObservableCollection<ProductoTransferible> Resultados { get; } = new();

    public bool HayResultados => Resultados.Count > 0;

    public TransferenciasViewModel()
    {
        Resultados.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HayResultados));
    }

    [ObservableProperty]
    private ProductoTransferible? resultadoSeleccionado;

    public ObservableCollection<RenglonTransferencia> Renglones { get; } = new();

    [ObservableProperty]
    private RenglonTransferencia? renglonSeleccionado;

    [ObservableProperty]
    private string observaciones = string.Empty;

    [ObservableProperty]
    private string supervisorUsuario = string.Empty;

    [ObservableProperty]
    private string supervisorPassword = string.Empty;

    [ObservableProperty]
    private Transferencia? ultimaEnviada;

    public string TextoTotales =>
        $"{Renglones.Count} {(Renglones.Count == 1 ? "partida" : "partidas")} · {ProductoTransferible.Numero(Renglones.Sum(r => r.Cantidad))} unidades";

    public bool HayRenglones => Renglones.Count > 0;


    partial void OnTextoBusquedaChanged(string value)
    {
        _busqueda?.Cancel();
        _busqueda = new CancellationTokenSource();
        var token = _busqueda.Token;
        var texto = value.Trim();

        if (texto.Length < 2)
        {
            Resultados.Clear();
            return;
        }

        _ = BuscarAsync(texto, token);
    }


    private async Task BuscarAsync(string texto, CancellationToken token)
    {
        try
        {
            await Task.Delay(250, token);
            var r = await _servicio.BuscarProductosAsync(texto);
            if (token.IsCancellationRequested)
                return;

            Resultados.Clear();

            if (!r.Ok)
            {
                MensajeError = r.Msg ?? "No fue posible buscar productos.";
                return;
            }

            foreach (var p in r.Data ?? new())
                Resultados.Add(p);

            ResultadoSeleccionado = Resultados.FirstOrDefault();
        }
        catch (TaskCanceledException)
        {
        }
    }


    /// <summary>Enter en el buscador: si el código coincide exacto, agrega directo.</summary>
    public async Task AgregarDesdeBusquedaAsync()
    {
        var texto = TextoBusqueda.Trim();
        if (texto.Length == 0)
            return;

        // Escáner: puede llegar antes de que termine la búsqueda con retraso.
        if (Resultados.Count == 0)
        {
            var r = await _servicio.BuscarProductosAsync(texto);
            Resultados.Clear();
            foreach (var p in r.Data ?? new())
                Resultados.Add(p);
            ResultadoSeleccionado = Resultados.FirstOrDefault();
        }

        var exacto = Resultados.FirstOrDefault(p =>
            string.Equals(p.CodigoBarras, texto, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(p.Codigo, texto, StringComparison.OrdinalIgnoreCase));

        AgregarProducto(exacto ?? ResultadoSeleccionado);
    }


    [RelayCommand]
    public void AgregarProducto(ProductoTransferible? producto)
    {
        if (producto is null)
            return;

        MensajeError = string.Empty;
        MensajeInfo = string.Empty;

        var existente = Renglones.FirstOrDefault(r =>
            r.Producto.IdProducto == producto.IdProducto && r.Producto.IdPresentacion == producto.IdPresentacion);

        if (existente is not null)
        {
            existente.TextoCantidad = ProductoTransferible.Numero(existente.Cantidad + 1);
            RenglonSeleccionado = existente;
        }
        else
        {
            var renglon = new RenglonTransferencia(producto);
            renglon.PropertyChanged += (_, _) => NotificarTotales();
            Renglones.Add(renglon);
            RenglonSeleccionado = renglon;
        }

        TextoBusqueda = string.Empty;
        Resultados.Clear();
        RenovarOperacion();
        NotificarTotales();
        EnfocarCantidad?.Invoke();
    }


    [RelayCommand]
    private void QuitarRenglon(RenglonTransferencia? renglon)
    {
        renglon ??= RenglonSeleccionado;
        if (renglon is null)
            return;

        Renglones.Remove(renglon);
        RenovarOperacion();
        NotificarTotales();
    }


    private void NotificarTotales()
    {
        OnPropertyChanged(nameof(TextoTotales));
        OnPropertyChanged(nameof(HayRenglones));
    }


    partial void OnDestinoChanged(UnidadInventario? value) => RenovarOperacion();


    [RelayCommand]
    public async Task EnviarAsync()
    {
        MensajeError = string.Empty;
        MensajeInfo = string.Empty;

        if (!PuedeTransferir)
        {
            MensajeError = "Esta caja no tiene permiso para transferir (se activa en Panel PV › cajas).";
            return;
        }

        if (Destino is null)
        {
            MensajeError = "Elige la bodega destino.";
            return;
        }

        if (Renglones.Count == 0)
        {
            MensajeError = "Agrega al menos un producto.";
            return;
        }

        var malo = Renglones.FirstOrDefault(r => r.Invalida || r.Excede);
        if (malo is not null)
        {
            RenglonSeleccionado = malo;
            MensajeError = $"{malo.Producto.Nombre}: {malo.TextoAviso}.";
            return;
        }

        if (string.IsNullOrWhiteSpace(SupervisorUsuario) || string.IsNullOrEmpty(SupervisorPassword))
        {
            MensajeError = "El supervisor debe escribir su usuario y contraseña para autorizar.";
            return;
        }

        if (!PosSession.TieneTurnoActivo)
        {
            MensajeError = "Abre turno para hacer transferencias.";
            return;
        }

        EstaCargando = true;

        try
        {
            var r = await _servicio.EnviarAsync(new EnviarTransferenciaRequest
            {
                UuidOperacion = _uuid,
                IdCaja = PosSession.IdCaja,
                IdTurno = PosSession.IdTurno,
                IdDestino = Destino.Id,
                Observaciones = string.IsNullOrWhiteSpace(Observaciones) ? null : Observaciones.Trim(),
                Detalles = Renglones.Select(x => new DetalleEnvio
                {
                    IdProducto = x.Producto.IdProducto,
                    IdPresentacion = x.Producto.IdPresentacion,
                    Cantidad = x.Cantidad
                }).ToList(),
                SupervisorUsuario = SupervisorUsuario.Trim(),
                SupervisorPassword = SupervisorPassword
            });

            // Un rechazo posterior no aclara la duda de un envío anterior: solo
            // se quita cuando el servidor confirma la transferencia (abajo).
            var sinTransferencia = r.Data is null || string.IsNullOrWhiteSpace(r.Data.Folio) && r.Data.Id == 0;

            if (r.SinConfirmar || r.Ok && sinTransferencia)
                _envioSinConfirmar = true;

            if (!r.Ok || r.Data is null || sinTransferencia)
            {
                MensajeError = r.Msg ?? "No fue posible registrar la transferencia.";

                // Sin existencia: se actualiza lo disponible de cada renglón.
                foreach (var falta in TransferenciasService.RenglonesSinExistencia())
                {
                    var renglon = Renglones.FirstOrDefault(x =>
                        x.Producto.IdProducto == falta.IdProducto && x.Producto.IdPresentacion == falta.IdPresentacion);
                    if (renglon is not null)
                    {
                        renglon.Producto.Disponible = falta.Disponible;
                        var texto = renglon.TextoCantidad;
                        renglon.TextoCantidad = string.Empty;
                        renglon.TextoCantidad = texto;
                    }
                }

                if (r.Codigo is "AUTORIZACION_INVALIDA" or "AUTORIZADOR_BLOQUEADO")
                    SupervisorPassword = string.Empty;

                return;
            }

            _envioSinConfirmar = false;

            var t = r.Data;
            t.Usuario ??= PosSession.NombreUsuario;
            UltimaEnviada = t;
            SupervisorPassword = string.Empty;

            MensajeInfo = $"Transferencia {t.TextoFolio} enviada a {t.Destino?.Nombre ?? Destino.Nombre}: {t.TextoResumen}. " +
                          "Ya está disponible en destino." +
                          (t.EntreEmpresas ? " ⚠ Es entre empresas distintas: requiere documento fiscal aparte." : string.Empty);

            // El servidor regresó la de un intento anterior y no es lo que hay en
            // pantalla: lo capturado sigue sin enviarse y no se borra.
            var esLaAnterior = t.Idempotente && !EsLoCapturado(t);

            if (esLaAnterior)
                MensajeInfo = $"La transferencia {t.TextoFolio} a {t.Destino?.Nombre} ({t.TextoResumen}) ya había quedado registrada en un intento anterior. " +
                              "Lo que tienes en pantalla NO se ha enviado: quita lo que ya va en ese ticket y vuelve a confirmar.";

            if (ImprimirTransferencia is not null && !await ImprimirTransferencia(t))
                MensajeInfo += " No se pudo imprimir el ticket: reimprímelo desde «Del día».";

            if (!esLaAnterior)
            {
                Renglones.Clear();
                Observaciones = string.Empty;
            }

            _uuid = Guid.NewGuid().ToString();
            NotificarTotales();
            await CargarDiaAsync();
            EnfocarBusqueda?.Invoke();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    /// <summary>¿La transferencia registrada lleva el mismo destino, productos y cantidades que la pantalla?</summary>
    private bool EsLoCapturado(Transferencia t)
    {
        // Sin el detalle no se puede comparar: se toma como la misma.
        if (t.Destino is null || t.Detalles.Count == 0)
            return true;

        static Dictionary<(int, int), decimal> Sumar(IEnumerable<(int Producto, int Presentacion, decimal Cantidad)> renglones) =>
            renglones.GroupBy(x => (x.Producto, x.Presentacion))
                .ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad));

        var enviado = Sumar(t.Detalles.Select(d => (d.IdProducto, d.IdPresentacion, d.Cantidad)));
        var capturado = Sumar(Renglones.Select(x => (x.Producto.IdProducto, x.Producto.IdPresentacion, x.Cantidad)));

        return t.Destino.Id == Destino?.Id &&
               enviado.Count == capturado.Count &&
               enviado.All(e => capturado.TryGetValue(e.Key, out var c) && Math.Abs(c - e.Value) < 0.0005m);
    }


    // ===================== RECIBIR =====================

    [ObservableProperty]
    private string folioRecibir = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HayPorRecibir))]
    private Transferencia? porRecibir;

    public bool HayPorRecibir => PorRecibir is not null;

    public ObservableCollection<RenglonRecepcion> RenglonesRecepcion { get; } = new();

    [ObservableProperty]
    private bool conDiferencia;

    [ObservableProperty]
    private string notaRecepcion = string.Empty;

    public ObservableCollection<Transferencia> PendientesDeRecibir { get; } = new();


    [RelayCommand]
    public async Task BuscarFolioAsync(string? folio)
    {
        folio = (folio ?? FolioRecibir).Trim();
        if (folio.Length == 0)
            return;

        MensajeError = string.Empty;
        MensajeInfo = string.Empty;
        EstaCargando = true;

        try
        {
            var r = await _servicio.ConsultarAsync(folio);

            if (!r.Ok || r.Data is null)
            {
                MensajeError = r.Msg ?? "No se encontró esa transferencia.";
                return;
            }

            AbrirParaRecibir(r.Data);
        }
        finally
        {
            EstaCargando = false;
            FolioRecibir = string.Empty;
        }
    }


    [RelayCommand]
    private void AbrirPendiente(Transferencia? t)
    {
        if (t is not null)
            _ = BuscarFolioAsync(t.TextoFolio);
    }


    private void AbrirParaRecibir(Transferencia t)
    {
        PorRecibir = t;
        ConDiferencia = false;
        NotaRecepcion = string.Empty;
        RenglonesRecepcion.Clear();
        foreach (var d in t.Detalles)
            RenglonesRecepcion.Add(new RenglonRecepcion(d));

        if (!t.EsPendiente)
            MensajeInfo = $"{t.TextoFolio} ya está «{t.TextoEstado}»" +
                          (t.Recepcion?.Recibe is { } quien ? $" ({quien}, {t.Recepcion.Fecha})." : ".");
    }


    [RelayCommand]
    public async Task RecibirAsync()
    {
        if (PorRecibir is null)
            return;

        MensajeError = string.Empty;

        var request = new RecibirTransferenciaRequest { IdCaja = PosSession.IdCaja, Conforme = !ConDiferencia };

        if (ConDiferencia)
        {
            if (string.IsNullOrWhiteSpace(NotaRecepcion))
            {
                MensajeError = "Escribe qué faltó o sobró (nota obligatoria).";
                return;
            }

            if (RenglonesRecepcion.Any(x => x.Recibido < 0))
            {
                MensajeError = "Revisa las cantidades recibidas.";
                return;
            }

            request.Nota = NotaRecepcion.Trim();
            request.Detalles = RenglonesRecepcion.Select(x => new DetalleRecibido
            {
                IdProducto = x.Detalle.IdProducto,
                IdPresentacion = x.Detalle.IdPresentacion,
                CantidadRecibida = x.Recibido
            }).ToList();
        }

        EstaCargando = true;

        try
        {
            var r = await _servicio.RecibirAsync(PorRecibir.Id, request);

            if (!r.Ok)
            {
                MensajeError = r.Msg ?? "No fue posible registrar la recepción.";
                return;
            }

            MensajeInfo = $"{PorRecibir.TextoFolio}: {(ConDiferencia ? "recibido con diferencia (Inventarios hará el ajuste)" : "recibido conforme")}. ✓";
            PorRecibir = null;
            RenglonesRecepcion.Clear();
            await CargarDiaAsync();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private void CancelarRecepcion()
    {
        PorRecibir = null;
        RenglonesRecepcion.Clear();
    }


    // ===================== DEL DÍA =====================

    public ObservableCollection<Transferencia> Enviadas { get; } = new();
    public ObservableCollection<Transferencia> Recibidas { get; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DiaCerrado), nameof(DiaAbierto))]
    private CierreResumen? cierre;

    public bool DiaCerrado => Cierre is not null;
    public bool DiaAbierto => Cierre is null;

    public string TextoResumenDia =>
        $"Enviadas hoy: {Enviadas.Count} · Recibidas hoy: {Recibidas.Count} · Por firmar: {PendientesDeRecibir.Count}";


    [RelayCommand]
    public async Task CargarDiaAsync()
    {
        var r = await _servicio.DelDiaAsync();
        if (!r.Ok || r.Data is null)
            return;

        Enviadas.Clear();
        foreach (var t in r.Data.Enviadas) Enviadas.Add(t);

        Recibidas.Clear();
        PendientesDeRecibir.Clear();
        foreach (var t in r.Data.Recibidas)
        {
            Recibidas.Add(t);
            if (t.EsPendiente)
                PendientesDeRecibir.Add(t);
        }

        Cierre = r.Data.Cierre;
        OnPropertyChanged(nameof(TextoResumenDia));
    }


    [RelayCommand]
    private async Task ReimprimirAsync(Transferencia? t)
    {
        if (t is null || ImprimirTransferencia is null)
            return;

        MensajeError = string.Empty;
        MensajeInfo = string.Empty;

        // El listado no trae los renglones: se consulta el detalle completo.
        // Por id cuando se conoce: «TRF-00001» puede ser solo el texto que arma
        // el POS si la transferencia no trae folio.
        var r = await _servicio.ConsultarAsync(t.Id > 0 ? t.Id.ToString() : t.TextoFolio);
        if (!r.Ok || r.Data is null)
        {
            MensajeError = r.Msg ?? "No fue posible consultar la transferencia.";
            return;
        }

        // Antes no se avisaba nada: si no había impresora parecía que el botón no servía.
        if (await ImprimirTransferencia(r.Data))
            MensajeInfo = $"Transferencia {t.TextoFolio} reimpresa.";
        else
            MensajeError =
                $"No se pudo imprimir {t.TextoFolio}. Revisa que la impresora esté encendida y configurada " +
                "(Configuración > Impresora) e inténtalo de nuevo.";
    }


    [RelayCommand]
    public async Task CerrarDiaAsync()
    {
        MensajeError = string.Empty;

        if (string.IsNullOrWhiteSpace(SupervisorUsuario) || string.IsNullOrEmpty(SupervisorPassword))
        {
            MensajeError = "Para cerrar el día, el supervisor escribe su usuario y contraseña.";
            return;
        }

        EstaCargando = true;

        try
        {
            var r = await _servicio.CerrarDiaAsync(new CerrarDiaRequest
            {
                IdCaja = PosSession.IdCaja,
                SupervisorUsuario = SupervisorUsuario.Trim(),
                SupervisorPassword = SupervisorPassword
            });

            SupervisorPassword = string.Empty;

            if (!r.Ok || r.Data is null)
            {
                MensajeError = r.Msg ?? "No fue posible cerrar el día.";
                return;
            }

            MensajeInfo = $"Día cerrado: {r.Data.FolioCierre} · {r.Data.Transferencias.Count} transferencias.";

            if (ImprimirCierre is not null && !await ImprimirCierre(r.Data))
                MensajeInfo += " No se pudo imprimir el reporte.";

            await CargarDiaAsync();
        }
        finally
        {
            EstaCargando = false;
        }
    }


    [RelayCommand]
    private async Task ReimprimirCierreAsync()
    {
        if (Cierre?.Folio is not { } folio || ImprimirCierre is null)
            return;

        var r = await _servicio.ConsultarCierreAsync(folio);
        if (r.Ok && r.Data is not null)
            await ImprimirCierre(r.Data);
        else
            MensajeError = r.Msg ?? "No fue posible consultar el cierre.";
    }
}
