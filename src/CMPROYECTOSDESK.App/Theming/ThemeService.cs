using System.Windows;
using System.Windows.Media;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace CMPROYECTOSDESK.App.Theming;

/// <summary>
/// Traduce la fotografía del tema de Windows a recursos de WPF (§3).
///
/// El observador solo informa de lo que hay; decidir qué pinta la interfaz con esa
/// información es cosa de esta clase, que es la única que toca los recursos de la
/// aplicación. Así, cuando el usuario cambia de claro a oscuro, basta con volver a
/// ejecutar <see cref="Apply"/>: no hay estado repartido por las vistas.
/// </summary>
public sealed class ThemeService : IDisposable
{
    /// <summary>Clave del pincel de fondo del panel cuando no hay acrílico disponible.</summary>
    public const string PanelBackgroundKey = "CMPROYECTOSDESK.PanelBackground";

    /// <summary>Fondo de la cabecera y del pie, que pueden llevar un color propio.</summary>
    public const string PanelHeaderBackgroundKey = "CMPROYECTOSDESK.PanelHeaderBackground";

    public const string PanelBorderKey = "CMPROYECTOSDESK.PanelBorder";

    /// <summary>Color de «CMPROYECTOS» en el título.</summary>
    public const string BrandPrimaryKey = "CMPROYECTOSDESK.BrandPrimary";

    /// <summary>Color de «DESK» en el título.</summary>
    public const string BrandAccentKey = "CMPROYECTOSDESK.BrandAccent";

    /// <summary>Naranja de marca. Es el punto de partida, no necesariamente el color final.</summary>
    private static readonly Rgb BrandOrange = new(0xFF, 0x7A, 0x1F);

    public const string AccentBrushKey = "CMPROYECTOSDESK.Accent";

    public const string FontFamilyKey = "CMPROYECTOSDESK.FontFamily";

    public const string BaseFontSizeKey = "CMPROYECTOSDESK.BaseFontSize";

    private const double BaseFontSize = 13.0;

    /// <summary>Azul de Windows, por si no se puede leer el color de énfasis del sistema.</summary>
    private static readonly Color DefaultAccent = Color.FromRgb(0x00, 0x78, 0xD4);

    /// <summary>
    /// Segoe UI Variable solo existe en Windows 11. La lista de repliegue deja que WPF
    /// caiga en Segoe UI, que es la tipografía de sistema en Windows 10.
    /// </summary>
    private const string FontStack = "Segoe UI Variable Text, Segoe UI, Segoe UI Symbol";

    private readonly IThemeWatcher _watcher;
    private readonly ISettingsService _settings;
    private readonly ILogger<ThemeService> _logger;
    private bool _started;
    private bool _disposed;

    public ThemeService(
        IThemeWatcher watcher, ISettingsService settings, ILogger<ThemeService> logger)
    {
        _watcher = watcher;
        _settings = settings;
        _logger = logger;

        // Cambiar los colores en los ajustes tiene que verse al instante, sin reiniciar.
        _settings.SettingsChanged += (_, _) => Apply(_watcher.Current);
    }

    public ThemeSnapshot Current => _watcher.Current;

    /// <summary>Se dispara después de aplicar un tema, para que las ventanas se repinten.</summary>
    public event EventHandler<ThemeSnapshot>? Applied;

    /// <summary>
    /// Arranca la vigilancia enganchada a la ventana indicada y aplica el tema actual.
    /// </summary>
    public void Start(nint windowHandle)
    {
        if (_started)
        {
            return;
        }

        _watcher.ThemeChanged += OnThemeChanged;
        _watcher.Start(windowHandle);
        _started = true;

        Apply(_watcher.Current);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _watcher.ThemeChanged -= OnThemeChanged;
        _disposed = true;
    }

    private void OnThemeChanged(object? sender, ThemeSnapshot snapshot) => Apply(snapshot);

    private void Apply(ThemeSnapshot snapshot)
    {
        // Windows tiene dos modos independientes: uno para las aplicaciones y otro para el
        // sistema —barra de tareas, menú Inicio, centro de actividades—. El panel de CMPROYECTOSDESK
        // vive acoplado al borde de la pantalla y se lee como parte del shell, no como una
        // ventana de aplicación, así que quien manda aquí es el modo del sistema. Es lo que
        // hace que combine con la barra de tareas en lugar de contrastar con ella.
        var dark = ShouldUseDarkChrome(snapshot);

        var theme = snapshot.HighContrast
            ? ApplicationTheme.HighContrast
            : dark ? ApplicationTheme.Dark : ApplicationTheme.Light;

        // El fondo lo aplica CMPROYECTOSDESK con la política de acento de user32, no WPF-UI: en
        // Windows 10 su repliegue automático a Mica no hace nada. De ahí WindowBackdropType.None.
        ApplicationThemeManager.Apply(theme, WindowBackdropType.None, updateAccent: false);

        var look = _settings.Current;

        // Un color de énfasis propio solo se usa si el usuario lo ha puesto; en caso
        // contrario manda el de Windows, que es lo que espera por defecto (§3).
        var accent = look.UseCustomColors && look.AccentColorOverride.Length > 0
            ? ParseColor(look.AccentColorOverride, ParseColor(snapshot.AccentColor, DefaultAccent))
            : ParseColor(snapshot.AccentColor, DefaultAccent);

        ApplicationAccentColorManager.Apply(
            accent, theme, systemGlassColor: false, systemAccentColor: !look.UseCustomColors);

        var resources = System.Windows.Application.Current.Resources;
        resources[AccentBrushKey] = Freeze(new SolidColorBrush(accent));
        resources[PanelBackgroundKey] = Freeze(new SolidColorBrush(BodyColor(snapshot, dark, look)));
        resources[PanelHeaderBackgroundKey] = Freeze(new SolidColorBrush(HeaderColor(snapshot, dark, look)));
        resources[PanelBorderKey] = Freeze(new SolidColorBrush(PanelBorderColor(snapshot, dark)));
        resources[FontFamilyKey] = new FontFamily(FontStack);

        ApplyTextColors(resources, look, snapshot);
        ApplyBrandColors(resources, HeaderColor(snapshot, dark, look));

        // La escala de texto de accesibilidad multiplica el tamaño base; el escalado por
        // PPP lo aplica Windows aparte y no debe contarse dos veces.
        resources[BaseFontSizeKey] = Math.Round(BaseFontSize * snapshot.TextScaleFactor, 1);

        _logger.LogInformation(
            "Tema aplicado: {Theme}. Acrílico disponible: {Acrylic}. Escala de texto: {Scale}.",
            theme,
            snapshot.AcrylicSupported && snapshot.TransparencyEnabled,
            snapshot.TextScaleFactor);

        Applied?.Invoke(this, snapshot);
    }

    /// <summary>
    /// Decide si el panel se pinta oscuro. Se mira el modo del sistema porque el panel es
    /// una superficie del shell; con contraste alto manda la preferencia de accesibilidad.
    /// </summary>
    public static bool ShouldUseDarkChrome(ThemeSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        return snapshot.HighContrast ? snapshot.IsDarkMode : snapshot.IsSystemDarkMode;
    }

    /// <summary>
    /// Color del cuerpo del panel. Con acrílico se usa una capa casi opaca que deja
    /// insinuarse el desenfoque; sin él, un color sólido (§3).
    ///
    /// El acrílico de Windows 10 mezcla el fondo por luminosidad, así que sobre una ventana
    /// clara devuelve una superficie lavada: con una capa muy translúcida el texto se
    /// volvía ilegible. Por eso la opacidad de partida es alta, y el usuario puede subirla
    /// al 100 % si quiere un color exacto sin mezcla ninguna.
    /// </summary>
    private static Color BodyColor(ThemeSnapshot snapshot, bool dark, ApplicationSettings look)
    {
        if (snapshot.HighContrast)
        {
            // El contraste alto manda sobre cualquier preferencia estética.
            return dark ? Colors.Black : Colors.White;
        }

        if (look.UseCustomColors)
        {
            return WithOpacity(ParseStatic(look.BodyColor, Color.FromRgb(0x0D, 0x0D, 0x0D)), look, snapshot);
        }

        var baseColor = dark
            ? Color.FromRgb(0x08, 0x08, 0x08)
            : Color.FromRgb(0xF7, 0xF7, 0xF7);

        return WithOpacity(baseColor, look, snapshot);
    }

    /// <summary>Color de la cabecera y el pie, un punto distinto del cuerpo para separarlos.</summary>
    private static Color HeaderColor(ThemeSnapshot snapshot, bool dark, ApplicationSettings look)
    {
        if (snapshot.HighContrast)
        {
            return dark ? Colors.Black : Colors.White;
        }

        if (look.UseCustomColors)
        {
            return WithOpacity(ParseStatic(look.HeaderColor, Color.FromRgb(0x16, 0x16, 0x16)), look, snapshot);
        }

        var baseColor = dark
            ? Color.FromRgb(0x14, 0x14, 0x14)
            : Color.FromRgb(0xEC, 0xEC, 0xEC);

        return WithOpacity(baseColor, look, snapshot);
    }

    /// <summary>
    /// Aplica la opacidad elegida. Sin acrílico disponible el color va siempre opaco: dejar
    /// transparencia sin desenfoque detrás solo deja ver el escritorio en crudo.
    /// </summary>
    private static Color WithOpacity(Color color, ApplicationSettings look, ThemeSnapshot snapshot)
    {
        var acrylic = snapshot.AcrylicSupported && snapshot.TransparencyEnabled;

        if (!acrylic)
        {
            return Color.FromRgb(color.R, color.G, color.B);
        }

        var percent = Math.Clamp(look.PanelOpacityPercent, 60, 100);
        var alpha = (byte)Math.Round(255 * percent / 100.0);

        return Color.FromArgb(alpha, color.R, color.G, color.B);
    }

    /// <summary>
    /// Sustituye los pinceles de texto de la librería cuando hay color personalizado. Se
    /// tocan los tres niveles a la vez para que el texto secundario siga distinguiéndose
    /// del principal en lugar de quedar todo del mismo tono.
    /// </summary>
    private static void ApplyTextColors(
        ResourceDictionary resources, ApplicationSettings look, ThemeSnapshot snapshot)
    {
        if (!look.UseCustomColors || snapshot.HighContrast)
        {
            return;
        }

        var text = ParseStatic(look.TextColor, Colors.White);

        resources["TextFillColorPrimaryBrush"] = Freeze(new SolidColorBrush(text));
        resources["TextFillColorSecondaryBrush"] =
            Freeze(new SolidColorBrush(Color.FromArgb(0xC8, text.R, text.G, text.B)));
        resources["TextFillColorTertiaryBrush"] =
            Freeze(new SolidColorBrush(Color.FromArgb(0x8C, text.R, text.G, text.B)));
    }

    /// <summary>
    /// Calcula los dos colores del título contra el fondo real de la cabecera.
    ///
    /// El usuario puede pintar la cabecera del color que quiera, así que fijar «blanco y
    /// naranja» y confiar en que nadie elija un fondo claro sería dejar el nombre de la
    /// aplicación ilegible a la primera. En vez de eso se mide el contraste: la parte
    /// blanca se vuelve oscura sobre fondos claros, y el naranja se aclara u oscurece
    /// —conservando su tono— hasta que se lea. Si el fondo no da margen suficiente, se
    /// queda en el que más contraste alcanzó: un naranja apagado pero legible es mejor que
    /// uno vivo e invisible.
    /// </summary>
    private static void ApplyBrandColors(ResourceDictionary resources, Color headerBackground)
    {
        // El fondo puede llevar alfa; sobre lo que de verdad se ve es sobre su color plano.
        var background = new Rgb(headerBackground.R, headerBackground.G, headerBackground.B);

        var primary = ColorContrast.BestTextColor(background);
        var accent = ColorContrast.EnsureContrast(
            BrandOrange, background, ColorContrast.LargeTextRatio);

        resources[BrandPrimaryKey] = Freeze(new SolidColorBrush(ToColor(primary)));
        resources[BrandAccentKey] = Freeze(new SolidColorBrush(ToColor(accent)));
    }

    private static Color ToColor(Rgb value) => Color.FromRgb(value.R, value.G, value.B);

    private static Color ParseStatic(string hex, Color fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex)!;
        }
        catch
        {
            return fallback;
        }
    }

    private static Color PanelBorderColor(ThemeSnapshot snapshot, bool dark)
    {
        if (snapshot.HighContrast)
        {
            return dark ? Colors.White : Colors.Black;
        }

        return dark
            ? Color.FromArgb(0x40, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x30, 0x00, 0x00, 0x00);
    }

    private static SolidColorBrush Freeze(SolidColorBrush brush)
    {
        // Congelar los pinceles evita que WPF los siga vigilando: son de solo lectura y se
        // comparten entre todas las vistas del panel.
        brush.Freeze();
        return brush;
    }

    private Color ParseColor(string hex, Color fallback)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(hex)!;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Color de énfasis «{Hex}» no válido; se usa el azul de Windows.", hex);
            return fallback;
        }
    }
}
