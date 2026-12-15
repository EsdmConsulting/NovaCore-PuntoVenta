using System;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Threading;
using NovaCoreESDM.ViewModels.Ventas;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Vista mostrador: el ticket como tabla grande. Clic elige el renglón
/// activo y doble clic abre su cantidad. El renglón activo siempre queda
/// a la vista (↑ ↓ y lo recién agregado).
/// </summary>
public partial class TicketMostradorView : UserControl
{
    private VentasViewModel? _vm;

    public TicketMostradorView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Enlazar(DataContext as VentasViewModel);
    }


    private void Enlazar(VentasViewModel? vm)
    {
        if (_vm is not null)
            _vm.PropertyChanged -= Vm_PropertyChanged;

        _vm = vm;

        if (_vm is not null)
            _vm.PropertyChanged += Vm_PropertyChanged;
    }


    private void Vm_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(VentasViewModel.RenglonActivo)
                           or nameof(VentasViewModel.MostrarTicketMostrador))
            Dispatcher.UIThread.Post(MostrarRenglonActivo, DispatcherPriority.Background);
    }


    private void MostrarRenglonActivo()
    {
        if (_vm?.RenglonActivo is not { } activo || !IsVisible)
            return;

        var indice = _vm.Carrito.IndexOf(activo);

        if (indice >= 0)
            TablaRenglones.ContainerFromIndex(indice)?.BringIntoView();
    }


    private void Fila_Tapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: RenglonTicket renglon })
            _vm?.SeleccionarRenglonTicketCommand.Execute(renglon);
    }


    private void Fila_DoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_vm is not null &&
            sender is Control { DataContext: RenglonTicket renglon } &&
            _vm.EditarCantidadCommand.CanExecute(renglon.Detalle))
        {
            _vm.EditarCantidadCommand.Execute(renglon.Detalle);
        }
    }
}
