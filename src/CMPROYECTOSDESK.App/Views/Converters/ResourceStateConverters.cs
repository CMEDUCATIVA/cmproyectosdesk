using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Views.Converters;

/// <summary>
/// Color del punto de estado (§10). La correspondencia sigue la del propio requisito:
/// verde activo, azul minimizado, gris cerrado, ámbar parcial o en curso, rojo error.
/// </summary>
public sealed class ResourceStateToBrushConverter : IValueConverter
{
    private static readonly SolidColorBrush Active = Frozen(0x4C, 0xAF, 0x50);
    private static readonly SolidColorBrush Minimized = Frozen(0x42, 0xA5, 0xF5);
    private static readonly SolidColorBrush Closed = Frozen(0x9E, 0x9E, 0x9E);
    private static readonly SolidColorBrush Partial = Frozen(0xFF, 0xC1, 0x07);
    private static readonly SolidColorBrush Working = Frozen(0xFF, 0x98, 0x00);
    private static readonly SolidColorBrush Error = Frozen(0xE5, 0x39, 0x35);

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is ResourceState state
            ? state switch
            {
                ResourceState.Active => Active,
                ResourceState.Minimized => Minimized,
                ResourceState.PartiallyActive => Partial,
                ResourceState.Opening or ResourceState.Closing => Working,
                ResourceState.NotFound or ResourceState.Error or ResourceState.Unlinked => Error,
                _ => Closed,
            }
            : Closed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    private static SolidColorBrush Frozen(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        return brush;
    }
}

/// <summary>
/// Color de la palabra dentro del distintivo de estado.
///
/// El distintivo va relleno del color a pleno, así que aquí no vale un color fijo: sobre el
/// verde y sobre el gris hay que escribir en negro, y sobre el rojo en blanco. Se elige con
/// la misma regla que usa la cabecera para su título, la de contraste, y por eso el
/// distintivo se lee igual con el tema oscuro y con el claro: la palabra no depende del
/// fondo del panel, sino del color de su propia pastilla.
/// </summary>
public sealed class ResourceStateToChipForegroundConverter : IValueConverter
{
    private static readonly ResourceStateToBrushConverter Colors = new();

    // Se guardan hechos y congelados: esto se pide una vez por fila y por cambio de estado,
    // y crear un pincel en cada llamada es basura que luego hay que recoger.
    private static readonly Dictionary<ResourceState, SolidColorBrush> Cache = [];

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var state = value is ResourceState resourceState ? resourceState : ResourceState.Closed;

        lock (Cache)
        {
            if (Cache.TryGetValue(state, out var cached))
            {
                return cached;
            }

            // El converter de color no mira el parámetro; se le pasa vacío a propósito.
            var fondo = ((SolidColorBrush)Colors.Convert(
                state, targetType, string.Empty, culture)).Color;

            var texto = ColorContrast.BestTextColor(new Rgb(fondo.R, fondo.G, fondo.B));

            var brush = new SolidColorBrush(Color.FromRgb(texto.R, texto.G, texto.B));

            brush.Freeze();
            Cache[state] = brush;

            return brush;
        }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Texto explicativo del estado, para la información emergente (§10).</summary>
public sealed class ResourceStateToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is ResourceState state
            ? state switch
            {
                ResourceState.Active => "Abierto",
                ResourceState.Minimized => "Minimizado",
                ResourceState.PartiallyActive => "Parcialmente abierto",
                ResourceState.Opening => "Abriendo…",
                ResourceState.Closing => "Cerrando…",
                ResourceState.NotFound => "No se encuentra el destino",
                ResourceState.Error => "Error en la última operación",
                ResourceState.Unlinked => "Se perdió el vínculo con la ventana",
                _ => "Cerrado",
            }
            : "Cerrado";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Muestra el elemento solo cuando el valor enlazado no es nulo.</summary>
public sealed class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Se muestra cuando el número enlazado es cero: para los estados vacíos.</summary>
public sealed class ZeroToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is int count && count == 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>El inverso: se muestra cuando el valor enlazado es nulo.</summary>
public sealed class NullToVisibleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is null ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
