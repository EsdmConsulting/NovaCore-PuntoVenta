using Avalonia.Controls;
using Avalonia.Interactivity;

namespace NovaCoreESDM.Views.Credito;

public partial class PagoCreditoTarjetaWindow : Window
{
    // =========================================================
    // DATOS
    // =========================================================

    public decimal TotalPago { get; }


    public string TipoTarjeta { get; private set; } =
        "CRÉDITO";


    public string Referencia { get; private set; } =
        string.Empty;


    // =========================================================
    // CONSTRUCTOR
    // =========================================================

    private readonly string _cliente;


    public PagoCreditoTarjetaWindow(
        decimal totalPago,
        string? cliente = null)
    {
        InitializeComponent();

        _cliente = cliente?.Trim() ?? string.Empty;


        TotalPago =
            totalPago;


        TextoTotal.Text =
            $"${totalPago:N2}";


        Opened +=
            (_, _) =>
            {
                ReferenciaTextBox.Focus();
                ReferenciaTextBox.SelectAll();
            };
    }


    // =========================================================
    // CAMBIO DE REFERENCIA
    // =========================================================

    private void Referencia_TextChanged(
        object? sender,
        TextChangedEventArgs e)
    {
        Referencia =
            ReferenciaTextBox
                .Text?
                .Trim()
            ?? string.Empty;


        ConfirmarButton.IsEnabled =
            !string.IsNullOrWhiteSpace(
                Referencia
            );
    }


    // =========================================================
    // CANCELAR
    // =========================================================

    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(false);
    }


    // =========================================================
    // CONFIRMAR
    // =========================================================

    private async void Confirmar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        if (
            string.IsNullOrWhiteSpace(
                Referencia
            )
        )
        {
            return;
        }


        if (
            TipoTarjetaComboBox
                .SelectedItem
            is ComboBoxItem item
        )
        {
            TipoTarjeta =
                item.Content?
                    .ToString()
                ?? "CRÉDITO";
        }


        // Revisar tipo, autorización y cliente antes de registrar.
        var revision = new NovaCoreESDM.Views.Ventas.ConfirmarTarjetaWindow(
            TotalPago,
            TipoTarjeta.StartsWith("D", System.StringComparison.OrdinalIgnoreCase),
            Referencia,
            _cliente,
            string.Empty,
            null,
            "Autorización / referencia");

        if (!await revision.ShowDialog<bool>(this))
        {
            ReferenciaTextBox.Focus();
            ReferenciaTextBox.SelectAll();
            return;
        }


        Close(true);
    }
}