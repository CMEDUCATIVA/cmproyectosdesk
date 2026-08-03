using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CMPROYECTOSDESK.App.Views.Controls;

/// <summary>
/// Campo para elegir un color (§3, personalización).
///
/// No se usa un selector de color completo a propósito: en un panel de ajustes, una rueda
/// cromática es más de lo que hace falta y menos práctica. Lo que resuelve el caso real es
/// una fila de colores sugeridos —un clic y listo— y una casilla hexadecimal para quien
/// tenga un color de marca concreto.
///
/// El valor escrito se valida en caliente: si no se puede interpretar, la muestra se queda
/// como estaba y el campo se marca, en vez de aceptar un color imposible.
/// </summary>
public partial class ColorField : UserControl
{
    private Color _color = Colors.Black;
    private bool _updating;

    public ColorField()
    {
        InitializeComponent();
    }

    /// <summary>Rótulo del campo.</summary>
    public string Label
    {
        get => LabelText.Text;
        set => LabelText.Text = value;
    }

    /// <summary>Explicación corta de a qué afecta el color.</summary>
    public string Hint
    {
        get => HintText.Text;
        set
        {
            HintText.Text = value;
            HintText.Visibility = string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// <summary>Colores sugeridos, en hexadecimal y separados por espacios.</summary>
    public string Presets
    {
        set => PresetList.ItemsSource = (value ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(hex => new PresetColor(hex))
            .ToList();
    }

    /// <summary>Color elegido, en formato <c>#AARRGGBB</c>.</summary>
    public string ColorHex
    {
        get => $"#{_color.A:X2}{_color.R:X2}{_color.G:X2}{_color.B:X2}";
        set => SetColor(value);
    }

    public Color SelectedColor => _color;

    public void SetColor(string? hex)
    {
        if (!TryParse(hex, out var color))
        {
            return;
        }

        _color = color;

        // La bandera evita que actualizar la casilla vuelva a disparar el análisis y se
        // coma lo que el usuario está escribiendo.
        _updating = true;
        HexBox.Text = ColorHex;
        _updating = false;

        UpdateSwatch();
    }

    private void OnHexChanged(object sender, TextChangedEventArgs e)
    {
        if (_updating)
        {
            return;
        }

        if (TryParse(HexBox.Text, out var color))
        {
            _color = color;
            HexBox.ClearValue(ForegroundProperty);
            UpdateSwatch();
        }
        else
        {
            // Se marca en rojo mientras el texto no sea un color válido, pero se deja
            // escribir: a mitad de teclear «#1A2B3C» hay estados intermedios inválidos.
            HexBox.Foreground = new SolidColorBrush(Color.FromRgb(0xE5, 0x39, 0x35));
        }
    }

    private void OnPresetClicked(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string hex })
        {
            SetColor(hex);
        }
    }

    private void UpdateSwatch()
    {
        var brush = new SolidColorBrush(_color);
        brush.Freeze();
        Swatch.Background = brush;
    }

    private static bool TryParse(string? hex, out Color color)
    {
        color = Colors.Black;

        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        try
        {
            var value = hex.Trim();
            if (!value.StartsWith('#'))
            {
                value = "#" + value;
            }

            // Sin canal alfa se asume opaco: es lo que espera quien escribe «#101010».
            if (value.Length == 7)
            {
                value = "#FF" + value[1..];
            }

            if (value.Length != 9)
            {
                return false;
            }

            color = (Color)ColorConverter.ConvertFromString(value)!;
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Un color sugerido de la fila.</summary>
    private sealed class PresetColor
    {
        public PresetColor(string hex)
        {
            Hex = hex;

            var brush = new SolidColorBrush(
                TryParse(hex, out var color) ? color : Colors.Transparent);

            brush.Freeze();
            Brush = brush;
        }

        public string Hex { get; }

        public Brush Brush { get; }
    }
}
