using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NovaCoreESDM.Models;
using NovaCoreESDM.Models.Productos;

namespace NovaCoreESDM.ViewModels.Ventas;

/// <summary>
/// Caja rápida (menú, solo en las cajas activadas en Configuración).
/// Es la misma venta (mismo carrito, precios, sin existencia, sin conexión y
/// cobro), con otra pantalla pensada para despachar rápido:
///   • Sin catálogo: el buscador y el ticket como tabla grande; al escribir
///     salen los resultados y al agregar regresa la tabla.
///   • Escanear → precio (solo si hay 2 o más) → piezas o kg → al carrito.
///   • ↑↓ recorren el carrito; ←→ quitan o agregan una pieza (0.1 kg).
///   • Quitar productos no pide motivo ni contraseña.
///   • Enter con el buscador vacío cobra; el cliente queda en Público
///     general y se elige con F9 solo si hace falta.
/// </summary>
public partial class VentasViewModel
{
    /// <summary>Paso de ← / → en productos por peso.</summary>
    public const decimal PasoKgCajaRapida = 0.1m;

    [ObservableProperty]
    private bool _modoCajaRapida;

    /// <summary>F9 en la Caja rápida: mostrar la tarjeta del cliente.</summary>
    [ObservableProperty]
    private bool _clienteVisibleCajaRapida;

    /// <summary>Renglón recién agregado que, tras elegir precio, pide piezas o kg.</summary>
    private DetalleVenta? _cantidadPendienteCajaRapida;


    /// <summary>El ticket se ve como tabla grande (vista mostrador o Caja rápida).</summary>
    public bool UsaTablaTicket => VistaMostrador || ModoCajaRapida;

    /// <summary>El renglón activo se resalta (teclado SAN, mostrador o Caja rápida).</summary>
    public bool ResaltarRenglonActivo => EsTecladoSan || VistaMostrador || ModoCajaRapida;

    /// <summary>En la Caja rápida la tarjeta del cliente solo sale con F9 o si ya se eligió uno.</summary>
    public bool MostrarTarjetaCliente =>
        !ModoCajaRapida ||
        ClienteVisibleCajaRapida ||
        ClientePosSeleccionado is not null;

    /// <summary>El botón «Vista normal» de la tabla es de la vista mostrador.</summary>
    public bool MostrarBotonVistaNormal => VistaMostrador && !ModoCajaRapida;

    public bool MostrarAtajosNovaCore => EsTecladoNovaCore && !ModoCajaRapida;

    public bool MostrarAtajosSan => EsTecladoSan && !ModoCajaRapida;

    public string TituloTablaTicket => ModoCajaRapida ? "Caja rápida" : "Ticket en captura";

    /// <summary>Tabla vacía en la Caja rápida: invita a escanear.</summary>
    public bool MostrarTablaVaciaCajaRapida => ModoCajaRapida && Carrito.Count == 0;


    private void IniciarCajaRapida()
    {
        PropertyChanged += CajaRapida_PropertyChanged;

        Carrito.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(MostrarTablaVaciaCajaRapida));

            // Venta terminada o cancelada: la siguiente empieza sin la tarjeta del cliente.
            if (Carrito.Count == 0)
                ClienteVisibleCajaRapida = false;
        };
    }


    private void CajaRapida_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(Productos):
                OnPropertyChanged(nameof(SinResultadosCajaRapida));
                break;

            case nameof(ClientePosSeleccionado):
            case nameof(ClienteVisibleCajaRapida):
                OnPropertyChanged(nameof(MostrarTarjetaCliente));
                break;
        }
    }


    partial void OnModoCajaRapidaChanged(bool value)
    {
        ClienteVisibleCajaRapida = false;
        CatalogoForzadoMostrador = false;
        _cantidadPendienteCajaRapida = null;

        if (RenglonActivo is not null)
            RenglonActivo.EsActivo = ResaltarRenglonActivo;

        OnPropertyChanged(nameof(UsaTablaTicket));
        OnPropertyChanged(nameof(ResaltarRenglonActivo));
        OnPropertyChanged(nameof(MostrarTarjetaCliente));
        OnPropertyChanged(nameof(MostrarBotonVistaNormal));
        OnPropertyChanged(nameof(TituloTablaTicket));
        OnPropertyChanged(nameof(MostrarTablaVaciaCajaRapida));
        OnPropertyChanged(nameof(TextoAyudaMostrador));
        OnPropertyChanged(nameof(MostrarAtajosNovaCore));
        OnPropertyChanged(nameof(MostrarAtajosSan));
        NotificarVistaMostrador();
    }


    /// <summary>
    /// Producto nuevo en el carrito: en la Caja rápida se elige el precio
    /// (si hay 2 o más) y luego las piezas o kg. Lo que ya trae el peso
    /// capturado (selector de presentación) no se vuelve a preguntar.
    /// </summary>
    private void DespuesDeAgregarNuevo(DetalleVenta detalle, bool variosPrecios, bool pesoCapturado)
    {
        var preguntarCantidad = ModoCajaRapida && !pesoCapturado && !detalle.EsPromocion;

        if (variosPrecios)
        {
            _cantidadPendienteCajaRapida = preguntarCantidad ? detalle : null;
            SolicitarPrecioAlAgregar?.Invoke(detalle);
            return;
        }

        if (preguntarCantidad)
            SolicitarEditarCantidad?.Invoke(detalle);
    }


    public bool SinResultadosCajaRapida => Productos.Count == 0;


    /// <summary>Clic en el chip del cliente (o F9): mostrar y enfocar la búsqueda de cliente.</summary>
    [RelayCommand]
    private void ElegirClienteCajaRapida()
    {
        // Si ya estaba a la vista, se vuelve a avisar para que el cursor vaya ahí.
        ClienteVisibleCajaRapida = false;
        ClienteVisibleCajaRapida = true;
    }


    /// <summary>
    /// Producto elegido de la lista de resultados: con una sola presentación
    /// entra directo (como al escanear: precio y cantidad); con varias se
    /// elige la presentación.
    /// </summary>
    public async Task AgregarResultadoCajaRapidaAsync(ProductoCatalogo producto)
    {
        MensajeError = string.Empty;

        var activas = producto.Presentaciones
            .Where(p => p is not null && p.Estatus == 1)
            .ToList();

        if (activas.Count == 0)
        {
            MensajeError = $"El producto {producto.NombreComercial} no tiene presentaciones activas.";
            return;
        }

        if (activas.Count == 1)
        {
            await AgregarPresentacionEscaneadaAsync(producto, activas[0]);
            return;
        }

        SolicitarSeleccionPresentacion?.Invoke(producto);
    }


    /// <summary>La vista lo llama al cerrar «Seleccionar precio»: ¿sigue pedir piezas o kg?</summary>
    public bool TomarCantidadPendienteCajaRapida(DetalleVenta detalle)
    {
        if (!ReferenceEquals(_cantidadPendienteCajaRapida, detalle))
            return false;

        _cantidadPendienteCajaRapida = null;
        return ModoCajaRapida && Carrito.Contains(detalle);
    }


    /// <summary>← / →: quita o agrega una pieza (0.1 kg) al renglón activo.</summary>
    public async Task AjustarRenglonActivoAsync(int direccion)
    {
        if (RenglonActivo is not { } detalle || detalle.EstaSincronizando)
            return;

        if (detalle.EsVentaPorPeso)
        {
            var nueva = Math.Round(detalle.Cantidad + direccion * PasoKgCajaRapida, 3);

            if (nueva <= 0m)
            {
                MensajeError = "Para quitar el producto usa Supr.";
                return;
            }

            await ActualizarCantidadManualAsync(detalle, nueva);
            return;
        }

        if (direccion > 0)
            await IncrementarCantidadAsync(detalle);
        else
            await DisminuirCantidadAsync(detalle);
    }
}
