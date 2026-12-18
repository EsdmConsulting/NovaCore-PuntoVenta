using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Mail;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using NovaCoreESDM.Models.Facturacion;
using NovaCoreESDM.Services.Facturacion;

namespace NovaCoreESDM.Views.Facturacion;

/// <summary>
/// Timbrar la factura de una venta ya cobrada. Uso de CFDI y forma de pago
/// vienen llenos (cliente / forma de mayor importe, PUE) y se pueden cambiar.
/// Si el PAC falla la venta sigue cobrada: la factura queda pendiente.
/// </summary>
public partial class FacturarVentaWindow : Window
{
    /// <summary>Lo último que respondió el servidor (null = no se intentó timbrar).</summary>
    public ResultadoFactura? Resultado { get; private set; }

    private readonly int _idVenta;
    private readonly FacturacionPosService _servicio = new();

    private readonly StackPanel _cargando;
    private readonly TextBlock _cargandoTexto;
    private readonly StackPanel _datos;
    private readonly TextBlock _cliente;
    private readonly TextBlock _fiscal;
    private readonly ComboBox _uso;
    private readonly ComboBox _forma;
    private readonly TextBox _correo;
    private readonly Border _resultado;
    private readonly TextBlock _resultadoTitulo;
    private readonly TextBlock _resultadoTexto;
    private readonly TextBlock _sugerencia;
    private readonly Button _timbrar;
    private readonly TextBlock _timbrarTexto;
    private readonly Button _omitir;
    private readonly Border _pdfBorde;
    private readonly TextBlock _pdfEstado;
    private readonly Button _imprimirPdf;
    private readonly Button _guardarPdf;
    private byte[]? _pdf;
    private bool _descargando;

    private bool _ocupado;
    private bool _terminado;


    public FacturarVentaWindow() : this(0, string.Empty, 0m) { }


    public FacturarVentaWindow(int idVenta, string folioTicket, decimal total)
    {
        AvaloniaXamlLoader.Load(this);

        _idVenta = idVenta;

        _cargando = this.FindControl<StackPanel>("CargandoPanel")!;
        _cargandoTexto = this.FindControl<TextBlock>("CargandoTextBlock")!;
        _datos = this.FindControl<StackPanel>("DatosPanel")!;
        _cliente = this.FindControl<TextBlock>("ClienteTextBlock")!;
        _fiscal = this.FindControl<TextBlock>("FiscalTextBlock")!;
        _uso = this.FindControl<ComboBox>("UsoComboBox")!;
        _forma = this.FindControl<ComboBox>("FormaComboBox")!;
        _correo = this.FindControl<TextBox>("CorreoTextBox")!;
        _resultado = this.FindControl<Border>("ResultadoBorder")!;
        _resultadoTitulo = this.FindControl<TextBlock>("ResultadoTituloTextBlock")!;
        _resultadoTexto = this.FindControl<TextBlock>("ResultadoTextBlock")!;
        _sugerencia = this.FindControl<TextBlock>("SugerenciaTextBlock")!;
        _timbrar = this.FindControl<Button>("TimbrarButton")!;
        _timbrarTexto = this.FindControl<TextBlock>("TimbrarTextBlock")!;
        _omitir = this.FindControl<Button>("OmitirButton")!;
        _pdfBorde = this.FindControl<Border>("PdfBorder")!;
        _pdfEstado = this.FindControl<TextBlock>("PdfEstadoTextBlock")!;
        _imprimirPdf = this.FindControl<Button>("ImprimirPdfButton")!;
        _guardarPdf = this.FindControl<Button>("GuardarPdfButton")!;

        KeyDown += (_, e) =>
        {
            if (!_pdfBorde.IsVisible) return;
            if (e.Key == Key.F5) { e.Handled = true; ImprimirPdf_Click(this, new RoutedEventArgs()); }
            else if (e.Key == Key.F6) { e.Handled = true; GuardarPdf_Click(this, new RoutedEventArgs()); }
        };

        this.FindControl<TextBlock>("DetalleTextBlock")!.Text =
            string.IsNullOrWhiteSpace(folioTicket) ? "Venta cobrada" : $"Ticket {folioTicket} · cobrado";
        this.FindControl<TextBlock>("TotalTextBlock")!.Text = total > 0 ? $"${total:N2}" : string.Empty;

        Opened += async (_, _) => await PrepararAsync();

        // No se cierra con la ✕ a media llamada al SAT.
        Closing += (_, e) =>
        {
            if (_ocupado)
                e.Cancel = true;
        };
    }


    private async Task PrepararAsync()
    {
        if (_idVenta <= 0)
            return;

        var respuesta = await _servicio.PrepararAsync(_idVenta);

        _cargando.IsVisible = false;

        if (!respuesta.Ok || respuesta.Data is null)
        {
            MostrarResultado(false, "No se puede timbrar desde la caja",
                (respuesta.Msg ?? "No fue posible preparar la factura.") +
                " La venta ya está cobrada; el cliente puede facturar en el portal con su ticket.");
            TerminarSinTimbrar();
            return;
        }

        var datos = respuesta.Data;

        // Ya estaba timbrada (otro intento, o se reabre): se usa esa misma.
        if (datos.Factura?.EsTimbrada == true)
        {
            Resultado = datos.Factura;
            MostrarSegunEstado(Resultado);
            return;
        }

        if (!datos.PuedeFacturar)
        {
            MostrarResultado(false, "Esta venta no se puede facturar aquí",
                datos.Motivo ?? "El servidor no permite facturarla desde la caja.");
            TerminarSinTimbrar();
            return;
        }

        _cliente.Text = datos.Cliente?.Nombre ?? "Cliente";
        _fiscal.Text = datos.Cliente?.TextoFiscal ?? string.Empty;

        _uso.ItemsSource = datos.UsosCfdi;
        _uso.SelectedItem = datos.UsosCfdi.FirstOrDefault(u => u.Clave == datos.UsoCfdi) ?? datos.UsosCfdi.FirstOrDefault();

        _forma.ItemsSource = datos.FormasPago;
        _forma.SelectedItem = datos.FormasPago.FirstOrDefault(f => f.Clave == datos.FormaPagoSat) ?? datos.FormasPago.FirstOrDefault();

        _correo.Text = datos.Correo ?? string.Empty;

        _datos.IsVisible = true;
        _timbrar.IsEnabled = _uso.SelectedItem is not null && _forma.SelectedItem is not null;
        _timbrar.Focus();
    }


    private async void Timbrar_Click(object? sender, RoutedEventArgs e)
    {
        if (_terminado)
        {
            Close(Resultado?.EsTimbrada == true);
            return;
        }

        if (_ocupado || _uso.SelectedItem is not ClaveSat uso || _forma.SelectedItem is not ClaveSat forma)
            return;

        var correo = _correo.Text?.Trim() ?? string.Empty;

        if (correo.Length > 0 && !CorreoValido(correo))
        {
            MostrarResultado(false, "Revisa el correo", "El correo no parece válido (o déjalo vacío).");
            _correo.Focus();
            return;
        }

        _ocupado = true;
        _timbrar.IsEnabled = false;
        _omitir.IsEnabled = false;
        _resultado.IsVisible = false;
        _cargandoTexto.Text = "Timbrando con el SAT… (puede tardar unos segundos)";
        _cargando.IsVisible = true;

        try
        {
            var respuesta = await _servicio.FacturarAsync(_idVenta, new FacturarVentaRequest
            {
                UsoCfdi = uso.Clave,
                FormaPagoSat = forma.Clave,
                Correo = correo.Length > 0 ? correo : null
            });

            if (!respuesta.Ok || respuesta.Data is null)
            {
                MostrarResultado(false, "No se pudo timbrar",
                    (respuesta.Msg ?? "Error al timbrar.") + " La venta quedó cobrada.");
                return;
            }

            Resultado = respuesta.Data;
            MostrarSegunEstado(Resultado);
        }
        finally
        {
            _cargando.IsVisible = false;
            _ocupado = false;
            _timbrar.IsEnabled = true;
            _omitir.IsEnabled = true;
        }
    }


    private void MostrarSegunEstado(ResultadoFactura r)
    {
        if (r.EsTimbrada)
        {
            var correo = r.CorreoEnviado switch
            {
                true => " PDF y XML enviados por correo.",
                false => " No se pudo enviar el correo; se puede reenviar desde la web.",
                _ => string.Empty
            };

            MostrarResultado(true, $"✓ Factura {r.SerieFolio} timbrada", $"UUID {r.Uuid}.{correo}");
            _pdfBorde.IsVisible = true;
            _datos.IsVisible = false;
            _terminado = true;
            _timbrarTexto.Text = "Continuar e imprimir (Enter)";
            _omitir.IsVisible = false;
            _timbrar.Focus();
            return;
        }

        if (r.RequiereRevision)
        {
            MostrarResultado(false, "⚠ Respuesta dudosa del SAT: no reintentar",
                (r.Mensaje ?? "El PAC no confirmó si se timbró.") +
                " La venta está cobrada. Para no duplicar la factura, un encargado debe revisarla en el portal del PAC antes de volver a intentarlo.",
                ambar: true);
            _datos.IsVisible = false;
            _terminado = true;
            _timbrarTexto.Text = "Continuar e imprimir (Enter)";
            _omitir.IsVisible = false;
            _timbrar.Focus();
            return;
        }

        var titulo = r.EsPendiente
            ? "⏳ El SAT no respondió: factura pendiente"
            : "⚠ El SAT rechazó la factura";

        var texto = (r.Mensaje ?? (r.EsPendiente
            ? "La factura quedó en espera."
            : "Revisa los datos del cliente.")) +
            " La venta ya está cobrada. Puedes reintentar ahora o después desde «Facturas pendientes».";

        MostrarResultado(false, titulo, texto, r.Sugerencia, ambar: r.EsPendiente);
        _timbrarTexto.Text = "Reintentar (Enter)";
        _omitir.Content = "Continuar sin factura (Esc)";
    }


    private void MostrarResultado(bool ok, string titulo, string texto, string? sugerencia = null, bool ambar = false)
    {
        var (fondo, borde, color) = ok
            ? ("#EAF7EF", "#BBE5C9", "#0B6B33")
            : ambar ? ("#FFF7E6", "#FCD9A0", "#9A3412") : ("#FEF2F2", "#FECACA", "#9F1239");

        _resultado.Background = Brush.Parse(fondo);
        _resultado.BorderBrush = Brush.Parse(borde);
        _resultadoTitulo.Foreground = Brush.Parse(color);
        _resultadoTexto.Foreground = Brush.Parse(color);
        _sugerencia.Foreground = Brush.Parse(color);

        _resultadoTitulo.Text = titulo;
        _resultadoTexto.Text = texto;
        _sugerencia.Text = string.IsNullOrWhiteSpace(sugerencia) ? string.Empty : $"Sugerencia: {sugerencia}";
        _sugerencia.IsVisible = !string.IsNullOrWhiteSpace(sugerencia);
        _resultado.IsVisible = true;
    }


    private void TerminarSinTimbrar()
    {
        _terminado = true;
        _timbrar.IsEnabled = true;
        _timbrarTexto.Text = "Continuar (Enter)";
        _omitir.IsVisible = false;
        _timbrar.Focus();
    }


    private static bool CorreoValido(string correo)
    {
        try
        {
            var direccion = new MailAddress(correo);
            return direccion.Address == correo && correo.Contains('.', StringComparison.Ordinal);
        }
        catch (FormatException)
        {
            return false;
        }
    }


    // =========================================================
    // PDF DE LA FACTURA: IMPRIMIR O GUARDAR
    // =========================================================

    private string NombrePdf()
    {
        var folio = new string((Resultado?.SerieFolio ?? $"venta-{_idVenta}")
            .Where(c => char.IsLetterOrDigit(c) || c is '-' or '_').ToArray());
        return $"Factura-{(folio.Length > 0 ? folio : _idVenta.ToString())}.pdf";
    }


    /// <summary>Descarga el PDF una sola vez (se reutiliza para imprimir y guardar).</summary>
    private async Task<byte[]?> ObtenerPdfAsync()
    {
        if (_pdf is not null)
            return _pdf;

        _descargando = true;
        _imprimirPdf.IsEnabled = _guardarPdf.IsEnabled = false;
        _pdfEstado.Text = "Descargando la factura…";

        try
        {
            var (pdf, error) = await _servicio.DescargarPdfAsync(_idVenta);
            if (pdf is null)
            {
                _pdfEstado.Text = (error ?? "No fue posible descargar la factura.") +
                                  " La factura sí está timbrada; también llega por correo o se descarga en la web.";
                return null;
            }

            _pdf = pdf;
            return pdf;
        }
        finally
        {
            _descargando = false;
            _imprimirPdf.IsEnabled = _guardarPdf.IsEnabled = true;
        }
    }


    private async void ImprimirPdf_Click(object? sender, RoutedEventArgs e)
    {
        if (_descargando || await ObtenerPdfAsync() is not { } pdf)
            return;

        try
        {
            var carpeta = Path.Combine(Path.GetTempPath(), "NovaCoreESDM", "Facturas");
            Directory.CreateDirectory(carpeta);
            var ruta = Path.Combine(carpeta, NombrePdf());
            await File.WriteAllBytesAsync(ruta, pdf);

            // Se abre en el visor de PDF de Windows (Edge, Acrobat…), desde ahí se imprime.
            Process.Start(new ProcessStartInfo(ruta) { UseShellExecute = true });
            _pdfEstado.Text = "Se abrió la factura en el visor de PDF: presiona Ctrl+P para imprimirla.";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"NO SE PUDO ABRIR EL PDF DE LA FACTURA: {ex.Message}");
            _pdfEstado.Text = "No se pudo abrir el visor de PDF en esta computadora. Usa «Guardar PDF» y ábrelo desde la carpeta.";
        }
    }


    private async void GuardarPdf_Click(object? sender, RoutedEventArgs e)
    {
        if (_descargando || await ObtenerPdfAsync() is not { } pdf)
            return;

        try
        {
            var archivo = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Guardar factura",
                SuggestedFileName = NombrePdf(),
                DefaultExtension = "pdf",
                ShowOverwritePrompt = true,
                FileTypeChoices = new[] { new FilePickerFileType("PDF") { Patterns = new[] { "*.pdf" } } }
            });

            if (archivo is null)
                return;

            await using var flujo = await archivo.OpenWriteAsync();
            if (flujo.CanSeek) flujo.SetLength(0);
            await flujo.WriteAsync(pdf);
            _pdfEstado.Text = $"Factura guardada: {archivo.Name}.";
        }
        catch (Exception ex)
        {
            Console.WriteLine($"NO SE PUDO GUARDAR EL PDF DE LA FACTURA: {ex.Message}");
            _pdfEstado.Text = "No se pudo guardar el archivo. Intenta en otra carpeta.";
        }
    }


    private void Omitir_Click(object? sender, RoutedEventArgs e)
    {
        if (!_ocupado)
            Close(false);
    }
}
