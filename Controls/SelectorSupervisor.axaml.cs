using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using NovaCoreESDM.Services.Auth;
using NovaCoreESDM.ViewModels;

namespace NovaCoreESDM.Controls;

/// <summary>
/// Campo «usuario del supervisor» que va sugiriendo nombres mientras se
/// escribe («El» → Elian, Elmo…), solo de quienes pueden autorizar.
/// El valor (<see cref="Usuario"/>) es el usuario de acceso que se manda al
/// servidor; también se puede escribir a mano.
/// </summary>
public partial class SelectorSupervisor : UserControl
{
    public static readonly StyledProperty<string?> UsuarioProperty =
        AvaloniaProperty.Register<SelectorSupervisor, string?>(nameof(Usuario), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>Control al que pasa el foco al elegir (la contraseña).</summary>
    public static readonly StyledProperty<Control?> SiguienteProperty =
        AvaloniaProperty.Register<SelectorSupervisor, Control?>(nameof(Siguiente));

    public string? Usuario
    {
        get => GetValue(UsuarioProperty);
        set => SetValue(UsuarioProperty, value);
    }

    public Control? Siguiente
    {
        get => GetValue(SiguienteProperty);
        set => SetValue(SiguienteProperty, value);
    }

    private readonly AutoCompleteBox _caja;
    private readonly TextBlock _nombre;
    private bool _sincronizando;


    public SelectorSupervisor()
    {
        AvaloniaXamlLoader.Load(this);

        _caja = this.FindControl<AutoCompleteBox>("Caja")!;
        _nombre = this.FindControl<TextBlock>("NombreTextBlock")!;

        // Coincide si todas las palabras escritas están en nombre, usuario o rol.
        _caja.ItemFilter = (texto, item) =>
        {
            if (item is not UsuarioCatalogoItem u)
                return false;

            var palabras = UsuarioCatalogoItem.SinAcentos(texto ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return palabras.All(p => u.TextoBusqueda.Contains(p));
        };

        // Al elegir, en el campo queda el usuario de acceso.
        _caja.ItemSelector = (_, item) => item is UsuarioCatalogoItem u ? u.Usuario : string.Empty;

        _caja.TextChanged += (_, _) =>
        {
            if (_sincronizando) return;
            _sincronizando = true;
            Usuario = _caja.Text;
            _sincronizando = false;
            MostrarNombre();
        };

        _caja.SelectionChanged += (_, _) =>
        {
            if (_caja.SelectedItem is UsuarioCatalogoItem)
            {
                MostrarNombre();
                if (Siguiente is { } siguiente)
                    Dispatcher.UIThread.Post(() => siguiente.Focus());
            }
        };

        // Enter con la lista abierta elige el primero.
        _caja.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter && _caja.IsDropDownOpen && _caja.SelectedItem is null)
            {
                var primero = (_caja.ItemsSource ?? Array.Empty<object>())
                    .Cast<object>()
                    .OfType<UsuarioCatalogoItem>()
                    .FirstOrDefault(u => _caja.ItemFilter!(_caja.Text, u));
                if (primero is not null)
                {
                    _caja.SelectedItem = primero;
                    _caja.IsDropDownOpen = false;
                    e.Handled = true;
                }
            }
        }, Avalonia.Interactivity.RoutingStrategies.Tunnel);

        AttachedToVisualTree += async (_, _) =>
        {
            var lista = await SupervisoresService.ObtenerAsync();
            _caja.ItemsSource = lista;
            MostrarNombre();
        };
    }


    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == UsuarioProperty && !_sincronizando && _caja is not null)
        {
            _sincronizando = true;
            _caja.Text = Usuario ?? string.Empty;
            if (string.IsNullOrEmpty(Usuario))
                _caja.SelectedItem = null;
            _sincronizando = false;
            MostrarNombre();
        }
    }


    /// <summary>Debajo del campo: «Elian Rueda · Supervisor operativo» si el usuario coincide.</summary>
    private void MostrarNombre()
    {
        var usuario = (_caja.Text ?? string.Empty).Trim();
        var u = (_caja.ItemsSource ?? Array.Empty<object>()).Cast<object>().OfType<UsuarioCatalogoItem>()
            .FirstOrDefault(x => string.Equals(x.Usuario, usuario, StringComparison.OrdinalIgnoreCase));

        _nombre.Text = u is null ? string.Empty : $"✓ {u.Nombre} · {u.Rol}";
        _nombre.IsVisible = u is not null;
    }


    public new void Focus() => _caja.Focus();
}
