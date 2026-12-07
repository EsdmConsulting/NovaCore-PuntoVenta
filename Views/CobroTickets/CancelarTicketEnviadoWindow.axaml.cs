using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.CobroTickets;

namespace NovaCoreESDM.Views.CobroTickets;

/// <summary>Cancelar un ticket enviado: motivo rápido o escrito.</summary>
public partial class CancelarTicketEnviadoWindow : Window
{
    public string Motivo { get; private set; } = string.Empty;

    private readonly TextBox _motivo;
    private readonly TextBlock _error;
    private readonly WrapPanel _motivos;
    private bool _ajustando;


    // Constructor sin parámetros para el diseñador.
    public CancelarTicketEnviadoWindow() : this(new TicketEnviado()) { }


    public CancelarTicketEnviadoWindow(TicketEnviado ticket)
    {
        AvaloniaXamlLoader.Load(this);

        _motivo = this.FindControl<TextBox>("MotivoTextBox")!;
        _error = this.FindControl<TextBlock>("ErrorTextBlock")!;
        _motivos = this.FindControl<WrapPanel>("MotivosPanel")!;

        this.FindControl<TextBlock>("PaseTextBlock")!.Text = ticket.NumeroPase;
        this.FindControl<TextBlock>("ClienteTextBlock")!.Text = ticket.TextoCliente;
        this.FindControl<TextBlock>("TotalTextBlock")!.Text = $"${ticket.Total:N2}";
        this.FindControl<TextBlock>("DetalleTextBlock")!.Text =
            string.Join(" · ", new[] { ticket.TextoProductos, ticket.TextoOrigen }.Where(t => !string.IsNullOrWhiteSpace(t)));

        // El más común viene marcado.
        if (_motivos.Children.OfType<ToggleButton>().FirstOrDefault() is { } primero)
        {
            primero.IsChecked = true;
            _motivo.Text = primero.Content?.ToString();
        }

        // Escribir otro motivo desmarca los rápidos.
        _motivo.TextChanged += (_, _) =>
        {
            _error.IsVisible = false;

            if (_ajustando)
                return;

            foreach (var boton in _motivos.Children.OfType<ToggleButton>())
                boton.IsChecked = string.Equals(boton.Content?.ToString(), _motivo.Text?.Trim());
        };

        Opened += (_, _) =>
        {
            _motivo.Focus();
            _motivo.SelectAll();
        };
    }


    private void Motivo_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton elegido)
            return;

        _ajustando = true;

        foreach (var boton in _motivos.Children.OfType<ToggleButton>())
            boton.IsChecked = ReferenceEquals(boton, elegido);

        _motivo.Text = elegido.Content?.ToString();
        _ajustando = false;
        _error.IsVisible = false;
    }


    private void No_Click(object? sender, RoutedEventArgs e) => Close(false);


    private void Si_Click(object? sender, RoutedEventArgs e)
    {
        var motivo = _motivo.Text?.Trim() ?? string.Empty;

        if (motivo.Length < 3)
        {
            _error.IsVisible = true;
            return;
        }

        Motivo = motivo;
        Close(true);
    }
}
