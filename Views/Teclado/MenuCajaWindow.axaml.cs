using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.Session;

namespace NovaCoreESDM.Views.Teclado;

/// <summary>
/// Teclado estilo SAN, F10: menú numerado con las operaciones de caja que
/// en NovaCore tienen tecla propia (retiro, reimpresión, abono…). Devuelve
/// la sección a la que se navega (mismos nombres que MainViewModel.Navegar)
/// o null si se cerró con Esc.
/// </summary>
public partial class MenuCajaWindow : Window
{
    private readonly List<(string Seccion, Button Boton)> _opciones = new();


    public MenuCajaWindow()
    {
        AvaloniaXamlLoader.Load(this);

        var panel = this.FindControl<StackPanel>("OpcionesPanel")!;

        var opciones = new List<(string Seccion, string Texto)>
        {
            ("RetiroEfectivo", "Retiro de efectivo"),
            ("Reimpresion", "Reimpresión de tickets"),
            ("AbonoCredito", "Abono a crédito"),
            ("Saldos", "Abono a monedero"),
            ("DocumentosCobro", "Cotizaciones / Remisiones"),
            ("Transferencias", "Transferencias entre bodegas"),
            ("Cortes", "Cortes de caja"),
            ("Cancelaciones", "Cancelaciones"),
            ("Devoluciones", "Devoluciones"),
        };

        if (!PosSession.CajaSoloVende)
            opciones.Insert(0, ("CobroTickets", "Bandeja de cobro y pedidos (F8)"));

        for (var i = 0; i < opciones.Count; i++)
        {
            var (seccion, texto) = opciones[i];
            var boton = new Button
            {
                Content = $"{i + 1}.  {texto}",
                Classes = { "opcion" },
            };
            boton.Click += (_, _) => Close(seccion);
            panel.Children.Add(boton);
            _opciones.Add((seccion, boton));
        }

        Opened += (_, _) => _opciones[0].Boton.Focus();

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape || e.Key == Key.F10)
            {
                e.Handled = true;
                Close(null);
                return;
            }

            var numero = e.Key switch
            {
                >= Key.D1 and <= Key.D9 => e.Key - Key.D1,
                >= Key.NumPad1 and <= Key.NumPad9 => e.Key - Key.NumPad1,
                _ => -1,
            };

            if (numero >= 0 && numero < _opciones.Count)
            {
                e.Handled = true;
                Close(_opciones[numero].Seccion);
                return;
            }

            if (e.Key is Key.Down or Key.Up)
            {
                e.Handled = true;
                var actual = _opciones.FindIndex(o => o.Boton.IsFocused);
                var siguiente = e.Key == Key.Down
                    ? (actual + 1) % _opciones.Count
                    : (actual - 1 + _opciones.Count) % _opciones.Count;
                _opciones[siguiente].Boton.Focus();
            }
        };
    }
}
