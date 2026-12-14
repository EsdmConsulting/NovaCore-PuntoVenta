using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using NovaCoreESDM.Models.Session;
using NovaCoreESDM.Services.Productos;

namespace NovaCoreESDM.Views.Teclado;

/// <summary>
/// Teclado estilo SAN, F9: existencia del producto en cada bodega de la
/// empresa (GET api/pos/productos/existencias). Solo consulta.
/// </summary>
public partial class ExistenciasWindow : Window
{
    public ExistenciasWindow() : this(0, string.Empty, string.Empty) { }


    public ExistenciasWindow(int idPresentacion, string producto, string presentacion)
    {
        AvaloniaXamlLoader.Load(this);

        this.FindControl<TextBlock>("ProductoTextBlock")!.Text = producto;
        this.FindControl<TextBlock>("PresentacionTextBlock")!.Text = presentacion;

        KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.Enter or Key.F9)
            {
                e.Handled = true;
                Close();
            }
        };

        Opened += async (_, _) =>
        {
            var estado = this.FindControl<TextBlock>("EstadoTextBlock")!;
            var lista = this.FindControl<ItemsControl>("BodegasItemsControl")!;

            var r = await new ProductosService().ObtenerExistenciasAsync(idPresentacion, PosSession.IdCaja);

            if (r.Res != 1)
            {
                estado.Text = string.IsNullOrWhiteSpace(r.Msg) ? "No se pudieron consultar las existencias." : r.Msg;
                return;
            }

            if (!string.IsNullOrWhiteSpace(r.Producto))
                this.FindControl<TextBlock>("ProductoTextBlock")!.Text =
                    string.IsNullOrWhiteSpace(r.Codigo) ? r.Producto : $"{r.Codigo} · {r.Producto}";

            if (!string.IsNullOrWhiteSpace(r.Presentacion))
                this.FindControl<TextBlock>("PresentacionTextBlock")!.Text =
                    string.IsNullOrWhiteSpace(r.UnidadMedida) ? r.Presentacion : $"{r.Presentacion} ({r.UnidadMedida})";

            estado.IsVisible = r.Data.Count == 0;
            estado.Text = "Este producto no tiene existencias registradas en ninguna bodega.";
            lista.ItemsSource = r.Data;
        };
    }
}
