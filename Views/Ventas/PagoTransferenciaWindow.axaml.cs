using System.Threading.Tasks;

using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Layout;

namespace NovaCoreESDM.Views.Ventas;

public partial class PagoTransferenciaWindow : Window
{
    public decimal TotalVenta { get; }


    // =========================================================
    // CUENTAS PARA TRANSFERENCIA
    // Tomadas de la hoja de cuentas de la tienda
    // (Distribuidora de Granos y Básicos LuisFer).
    // =========================================================

    private const string Beneficiario =
        "DISTRIBUIDORA DE GRANOS Y BASICOS LUISFER SA DE CV";

    private static readonly (string Banco, string Cuenta, string Clabe)[] CuentasTransferencia =
    {
        ("Banamex",      "Suc. 794 Cta. 9776",  "002790701279497760"),
        ("Banorte",      "107 993 4782",        "072790010799347823"),
        ("Santander",    "655 0561 7046",       "014790655056170460"),
        ("BBVA",         "01 1645 1853",        "012790001164518531"),
        ("BanBajío",     "3756 2550 0201",      "030790900032693098"),
        ("Banco Azteca", "2113136886",          "127180021131368862"),
    };


    public PagoTransferenciaWindow(
        decimal totalVenta)
    {
        InitializeComponent();


        TotalVenta =
            totalVenta;


        TextoTotal.Text =
            $"${totalVenta:N2}";


        TextoBeneficiario.Text =
            Beneficiario;

        foreach (var cuenta in CuentasTransferencia)
            ListaCuentas.Children.Add(
                CrearRenglonCuenta(cuenta.Banco, cuenta.Cuenta, cuenta.Clabe));
    }


    private Control CrearRenglonCuenta(
        string banco,
        string numeroCuenta,
        string clabe)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("120,*,Auto"),
            ColumnSpacing = 12
        };

        var nombre = new TextBlock { Text = banco };
        nombre.Classes.Add("banco");
        grid.Children.Add(nombre);

        var datos = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        var textoCuenta = new TextBlock { Text = $"Cuenta {numeroCuenta}" };
        textoCuenta.Classes.Add("cuentaNumero");
        var textoClabe = new TextBlock { Text = FormatearClabe(clabe) };
        textoClabe.Classes.Add("clabeCuenta");
        datos.Children.Add(textoCuenta);
        datos.Children.Add(textoClabe);
        Grid.SetColumn(datos, 1);
        grid.Children.Add(datos);

        var copiar = new Button { Content = "Copiar", Tag = clabe };
        copiar.Classes.Add("copiar");
        ToolTip.SetTip(copiar, $"Copiar CLABE {banco}");
        copiar.Click += CopiarClabe_Click;
        Grid.SetColumn(copiar, 2);
        grid.Children.Add(copiar);

        var borde = new Border { Child = grid };
        borde.Classes.Add("cuenta");
        return borde;
    }


    // 18 dígitos en grupos: 00 2790 7012 7949 7760
    private static string FormatearClabe(string clabe) =>
        clabe.Length == 18
            ? $"{clabe[..2]} {clabe[2..6]} {clabe[6..10]} {clabe[10..14]} {clabe[14..]}"
            : clabe;


    // =========================================================
    // COPIAR CLABE
    // =========================================================

    private async void CopiarClabe_Click(
        object? sender,
        RoutedEventArgs e)
    {
        var clipboard =
            TopLevel.GetTopLevel(this)?.Clipboard;

        var clabe =
            (sender as Button)?.Tag as string;

        if (clipboard is null ||
            string.IsNullOrWhiteSpace(clabe))
            return;

        await clipboard.SetTextAsync(
            clabe);

        if (sender is Button boton)
        {
            boton.Content =
                "¡Copiada!";

            await Task.Delay(2000);

            boton.Content =
                "Copiar";
        }
    }


    // =========================================================
    // REGRESAR
    // =========================================================

    private void Cancelar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        Close(false);
    }


    // =========================================================
    // CONFIRMAR TRANSFERENCIA
    // =========================================================

    private async void Confirmar_Click(
        object? sender,
        RoutedEventArgs e)
    {
        // Evitar doble clic.
        if (!ConfirmarButton.IsEnabled)
            return;


        // =====================================================
        // CONFIRMACIÓN FINAL
        // =====================================================

        var confirmacion =
            new ConfirmarTransferenciaWindow(
                TotalVenta
            );


        var owner =
            this;


        var confirmado =
            await confirmacion
                .ShowDialog<bool>(
                    owner
                );


        if (!confirmado)
            return;


        // =====================================================
        // MOSTRAR PROCESAMIENTO
        // =====================================================

        ConfirmarButton.IsEnabled =
            false;

        CancelarButton.IsEnabled =
            false;

        ProcesandoPanel.IsVisible =
            true;

        TextoMensaje.Text =
            string.Empty;

        TextoProcesando.Text =
            "Preparando registro de transferencia...";


        /*
         * Permitimos que Avalonia alcance a renderizar
         * el indicador antes de cerrar esta ventana.
         *
         * El registro real se realiza después en VentasView.
         */
        await Task.Delay(250);


        // =====================================================
        // CONFIRMADO
        // =====================================================

        Close(true);
    }
}