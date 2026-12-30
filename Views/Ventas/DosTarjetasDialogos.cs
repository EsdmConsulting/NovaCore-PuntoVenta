using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using NovaCoreESDM.Models.Tickets;

namespace NovaCoreESDM.Views.Ventas;

/// <summary>
/// Cobro con 2 tarjetas: 1) cuánto se cobra en la primera y 2) el aviso
/// antes de cobrar con la segunda (para no pasar la misma tarjeta dos veces).
/// </summary>
public static class DosTarjetasDialogos
{
    /// <summary>
    /// Pregunta cuánto se cobra en la PRIMERA tarjeta. null = regresó.
    /// El monto es mayor a 0 y menor que lo que falta por cobrar.
    /// </summary>
    public static async Task<decimal?> PedirMontoPrimeraAsync(Window owner, decimal porCobrar)
    {
        decimal? resultado = null;
        porCobrar = Math.Round(porCobrar, 2);

        var ventana = NuevaVentana("Cobro con 2 tarjetas");

        var caja = new TextBox
        {
            Height = 56,
            FontSize = 26,
            FontWeight = FontWeight.Bold,
            CornerRadius = new CornerRadius(14),
            HorizontalContentAlignment = HorizontalAlignment.Right,
            VerticalContentAlignment = VerticalAlignment.Center,
            Watermark = "$0.00"
        };

        var resumen = new TextBlock
        {
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse("#64748B"),
            Text = "Escribe lo que paga con la primera tarjeta. El resto se cobra con la segunda."
        };

        var regresar = Boton("Regresar (Esc)", "#FFFFFF", "#0F172A");
        var cobrar = Boton("Cobrar 1ª tarjeta (Enter)", "#1D4ED8", "#FFFFFF");
        cobrar.IsEnabled = false;

        decimal? Leer()
        {
            var limpio = (caja.Text ?? string.Empty).Replace("$", string.Empty).Replace(",", string.Empty).Trim();
            return decimal.TryParse(limpio, NumberStyles.Number, CultureInfo.InvariantCulture, out var v)
                ? Math.Round(v, 2)
                : null;
        }

        void Actualizar()
        {
            var monto = Leer();
            var valido = monto is > 0m && monto < porCobrar;
            cobrar.IsEnabled = valido;

            if (monto is null || monto <= 0m)
            {
                resumen.Text = "Escribe lo que paga con la primera tarjeta. El resto se cobra con la segunda.";
                resumen.Foreground = Brush.Parse("#64748B");
            }
            else if (monto >= porCobrar)
            {
                resumen.Text = $"Debe ser menos de ${porCobrar:N2}: si paga todo con una tarjeta, usa Tarjeta (2).";
                resumen.Foreground = Brush.Parse("#B91C1C");
            }
            else
            {
                resumen.Text = $"1ª tarjeta: ${monto:N2}   ·   2ª tarjeta: ${porCobrar - monto:N2}";
                resumen.Foreground = Brush.Parse("#15803D");
            }
        }

        void Aceptar()
        {
            if (!cobrar.IsEnabled)
                return;

            resultado = Leer();
            ventana.Close();
        }

        caja.TextChanged += (_, _) => Actualizar();
        regresar.Click += (_, _) => ventana.Close();
        cobrar.Click += (_, _) => Aceptar();

        ventana.KeyDown += (_, ev) =>
        {
            if (ev.Key == Key.Escape)
            {
                ev.Handled = true;
                ventana.Close();
            }
            else if (ev.Key == Key.Enter)
            {
                ev.Handled = true;
                Aceptar();
            }
        };

        ventana.Content = new StackPanel
        {
            Margin = new Thickness(24, 20),
            Spacing = 12,
            Children =
            {
                Etiqueta("COBRO CON 2 TARJETAS", "#1D4ED8"),
                new TextBlock
                {
                    Text = $"Por cobrar: ${porCobrar:N2}",
                    Foreground = Brush.Parse("#0F172A"),
                    FontSize = 24,
                    FontWeight = FontWeight.Bold
                },
                Etiqueta("¿CUÁNTO SE COBRA EN LA PRIMERA TARJETA?", "#64748B"),
                caja,
                resumen,
                Botones(regresar, cobrar)
            }
        };

        ventana.Opened += (_, _) => Dispatcher.UIThread.Post(() => caja.Focus(), DispatcherPriority.Input);

        await ventana.ShowDialog(owner);
        return resultado;
    }


    /// <summary>
    /// Aviso antes de cobrar con otra tarjeta cuando la venta ya tiene un
    /// pago con tarjeta. true = sí es otra tarjeta, se cobra.
    /// </summary>
    public static async Task<bool> ConfirmarSegundaAsync(
        Window owner,
        decimal porCobrar,
        IReadOnlyList<TicketPagoTarjeta> cobradas)
    {
        var resultado = false;
        var ventana = NuevaVentana("Segunda tarjeta");

        var detalle = cobradas.Count == 0
            ? "Esta venta ya tiene un pago con tarjeta."
            : "Ya se cobró en esta venta:\n" + string.Join("\n", cobradas.Select(t =>
                $"•  ${t.Importe:N2} con tarjeta" +
                (string.IsNullOrWhiteSpace(t.UltimosDigitos) ? string.Empty : $" ****{t.UltimosDigitos}") +
                (string.IsNullOrWhiteSpace(t.Autorizacion) ? string.Empty : $"  (aut. {t.Autorizacion})")));

        var regresar = Boton("No, regresar (Esc)", "#FFFFFF", "#0F172A");
        var cobrar = Boton($"Sí, cobrar ${porCobrar:N2} con otra tarjeta (Enter)", "#1D4ED8", "#FFFFFF");

        regresar.Click += (_, _) => ventana.Close();
        cobrar.Click += (_, _) => { resultado = true; ventana.Close(); };

        ventana.KeyDown += (_, ev) =>
        {
            if (ev.Key == Key.Escape)
            {
                ev.Handled = true;
                ventana.Close();
            }
            else if (ev.Key == Key.Enter)
            {
                ev.Handled = true;
                resultado = true;
                ventana.Close();
            }
        };

        ventana.Content = new StackPanel
        {
            Margin = new Thickness(24, 20),
            Spacing = 12,
            Children =
            {
                Etiqueta("SEGUNDA TARJETA", "#B45309"),
                new TextBlock
                {
                    Text = $"¿Cobrar ${porCobrar:N2} con otra tarjeta?",
                    Foreground = Brush.Parse("#0F172A"),
                    FontSize = 22,
                    FontWeight = FontWeight.Bold,
                    TextWrapping = TextWrapping.Wrap
                },
                new Border
                {
                    Background = Brush.Parse("#FFFFFF"),
                    BorderBrush = Brush.Parse("#E6EAEE"),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(12),
                    Padding = new Thickness(14, 10),
                    Child = new TextBlock
                    {
                        Text = detalle,
                        Foreground = Brush.Parse("#334155"),
                        FontSize = 13,
                        TextWrapping = TextWrapping.Wrap
                    }
                },
                new TextBlock
                {
                    Text = "Pide al cliente su SEGUNDA tarjeta. No vuelvas a pasar la que ya se cobró.",
                    Foreground = Brush.Parse("#B45309"),
                    FontSize = 13,
                    FontWeight = FontWeight.SemiBold,
                    TextWrapping = TextWrapping.Wrap
                },
                Botones(regresar, cobrar)
            }
        };

        ventana.Opened += (_, _) => Dispatcher.UIThread.Post(() => cobrar.Focus(), DispatcherPriority.Input);

        await ventana.ShowDialog(owner);
        return resultado;
    }


    /// <summary>
    /// El último cobro con tarjeta no se confirmó. true = el cajero ya revisó
    /// la terminal y quiere continuar. Enter NO continúa (hay que hacer clic).
    /// </summary>
    public static async Task<bool> ConfirmarCobroInciertoAsync(Window owner, decimal importe)
    {
        var resultado = false;
        var ventana = NuevaVentana("Cobro con tarjeta sin confirmar");

        var regresar = Boton("Regresar (Esc)", "#1D4ED8", "#FFFFFF");
        var continuar = Boton("Ya revisé la terminal, continuar", "#FFFFFF", "#0F172A");

        regresar.Click += (_, _) => ventana.Close();
        continuar.Click += (_, _) => { resultado = true; ventana.Close(); };

        ventana.KeyDown += (_, ev) =>
        {
            if (ev.Key == Key.Escape)
            {
                ev.Handled = true;
                ventana.Close();
            }
        };

        ventana.Content = new StackPanel
        {
            Margin = new Thickness(24, 20),
            Spacing = 12,
            Children =
            {
                Etiqueta("COBRO SIN CONFIRMAR", "#B45309"),
                new TextBlock
                {
                    Text = $"No se sabe si la terminal cobró ${importe:N2}",
                    Foreground = Brush.Parse("#0F172A"),
                    FontSize = 22,
                    FontWeight = FontWeight.Bold,
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock
                {
                    Text = "Revisa la terminal o el voucher antes de cobrar otra vez.\n\n" +
                           "•  Si SÍ cobró: continúa y elige Tarjeta con la misma terminal y el mismo importe para recuperar ese cobro. No cobres con otra forma de pago.\n" +
                           "•  Si NO cobró: continúa y cobra normal.",
                    Foreground = Brush.Parse("#334155"),
                    FontSize = 14,
                    TextWrapping = TextWrapping.Wrap
                },
                Botones(regresar, continuar)
            }
        };

        ventana.Opened += (_, _) => Dispatcher.UIThread.Post(() => regresar.Focus(), DispatcherPriority.Input);

        await ventana.ShowDialog(owner);
        return resultado;
    }


    // ---------------- piezas comunes ----------------

    private static Window NuevaVentana(string titulo) => new()
    {
        Title = titulo,
        Width = 500,
        SizeToContent = SizeToContent.Height,
        CanResize = false,
        ShowInTaskbar = false,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        Background = Brush.Parse("#F4F6F8")
    };

    private static TextBlock Etiqueta(string texto, string color) => new()
    {
        Text = texto,
        Foreground = Brush.Parse(color),
        FontSize = 11,
        FontWeight = FontWeight.Bold,
        LetterSpacing = 1.2
    };

    private static Button Boton(string texto, string fondo, string letra) => new()
    {
        Content = texto,
        Height = 50,
        HorizontalAlignment = HorizontalAlignment.Stretch,
        HorizontalContentAlignment = HorizontalAlignment.Center,
        VerticalContentAlignment = VerticalAlignment.Center,
        CornerRadius = new CornerRadius(14),
        Background = Brush.Parse(fondo),
        Foreground = Brush.Parse(letra),
        FontSize = 15,
        FontWeight = FontWeight.Bold
    };

    private static Grid Botones(Button izquierda, Button derecha)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,2*"), ColumnSpacing = 10, Margin = new Thickness(0, 4, 0, 0) };
        grid.Children.Add(izquierda);
        Grid.SetColumn(derecha, 1);
        grid.Children.Add(derecha);
        return grid;
    }
}
