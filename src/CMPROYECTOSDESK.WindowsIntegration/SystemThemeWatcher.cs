using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Lee la configuración visual de Windows y avisa en cuanto cambia (§3).
///
/// La detección es por mensajes de ventana, no por sondeo: Windows envía WM_SETTINGCHANGE,
/// WM_THEMECHANGED y WM_DWMCOLORIZATIONCOLORCHANGED a todas las ventanas de nivel superior
/// cuando el usuario toca el tema, así que basta con enganchar el procedimiento de ventana
/// del panel. Como esos mensajes llegan repetidos, solo se emite el evento si la
/// fotografía resultante es distinta de la anterior.
/// </summary>
public sealed class SystemThemeWatcher : IThemeWatcher
{
    private const string PersonalizeKey =
        @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

    private const string DwmKey = @"Software\Microsoft\Windows\DWM";

    /// <summary>Windows 10 1803: primera versión con acrílico utilizable desde Win32.</summary>
    private const int AcrylicMinimumBuild = 17134;

    /// <summary>Windows 11 21H2: primera versión con esquinas redondeadas nativas de DWM.</summary>
    private const int RoundedCornersMinimumBuild = 22000;

    private readonly ILogger<SystemThemeWatcher> _logger;
    private HwndSource? _source;
    private bool _disposed;

    public SystemThemeWatcher(ILogger<SystemThemeWatcher> logger)
    {
        _logger = logger;
        Current = Read();
    }

    public ThemeSnapshot Current { get; private set; }

    public event EventHandler<ThemeSnapshot>? ThemeChanged;

    public void Start(nint windowHandle)
    {
        if (_source is not null)
        {
            return;
        }

        _source = HwndSource.FromHwnd(windowHandle);
        if (_source is null)
        {
            _logger.LogWarning(
                "No se pudo enganchar el observador del tema al handle {Handle}.", windowHandle);
            return;
        }

        _source.AddHook(WndProc);
        Refresh();
        _logger.LogInformation(
            "Observador del tema activo. Modo oscuro: {Dark}, acrílico: {Acrylic}.",
            Current.IsDarkMode,
            Current.AcrylicSupported);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _source?.RemoveHook(WndProc);
        _source = null;
        _disposed = true;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        switch (msg)
        {
            case WindowMessages.WM_THEMECHANGED:
            case WindowMessages.WM_DWMCOLORIZATIONCOLORCHANGED:
            case WindowMessages.WM_DWMCOMPOSITIONCHANGED:
                Refresh();
                break;

            case WindowMessages.WM_SETTINGCHANGE:
                // Solo interesa el cambio de tema; WM_SETTINGCHANGE llega por decenas de
                // motivos distintos y releer todo en cada uno sería un desperdicio.
                if (lParam != nint.Zero)
                {
                    var area = Marshal.PtrToStringUni(lParam);
                    if (string.Equals(area, "ImmersiveColorSet", StringComparison.Ordinal)
                        || string.Equals(area, "WindowsThemeElement", StringComparison.Ordinal))
                    {
                        Refresh();
                    }
                }

                break;
        }

        return nint.Zero;
    }

    private void Refresh()
    {
        var snapshot = Read();
        if (snapshot == Current)
        {
            return;
        }

        Current = snapshot;
        _logger.LogInformation(
            "Tema de Windows actualizado. Oscuro: {Dark}, énfasis: {Accent}, transparencia: {Transparency}, contraste alto: {HighContrast}.",
            snapshot.IsDarkMode,
            snapshot.AccentColor,
            snapshot.TransparencyEnabled,
            snapshot.HighContrast);

        ThemeChanged?.Invoke(this, snapshot);
    }

    private ThemeSnapshot Read()
    {
        var build = Environment.OSVersion.Version.Build;
        var highContrast = SystemParameters.HighContrast;
        var transparency = ReadDword(PersonalizeKey, "EnableTransparency", 1) == 1;
        var (accent, accentLight, accentDark) = ReadAccentColors();

        return new ThemeSnapshot
        {
            IsDarkMode = ReadDword(PersonalizeKey, "AppsUseLightTheme", 1) == 0,
            IsSystemDarkMode = ReadDword(PersonalizeKey, "SystemUsesLightTheme", 1) == 0,
            AccentColor = accent,
            AccentLight = accentLight,
            AccentDark = accentDark,

            // Con contraste alto la transparencia se ignora aunque esté activada: §3 pide
            // eliminar los efectos y subir el contraste.
            TransparencyEnabled = transparency && !highContrast,
            HighContrast = highContrast,
            AnimationsEnabled = ReadClientAreaAnimation(),
            TextScaleFactor = ReadTextScaleFactor(),
            AcrylicSupported = build >= AcrylicMinimumBuild && !highContrast,
            NativeRoundedCornersSupported = build >= RoundedCornersMinimumBuild,
        };
    }

    private (string Accent, string Light, string Dark) ReadAccentColors()
    {
        try
        {
            // UISettings da las variantes claras y oscuras ya calculadas por el sistema,
            // que es exactamente lo que usan las aplicaciones nativas.
            var settings = new Windows.UI.ViewManagement.UISettings();
            return (
                ToHex(settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent)),
                ToHex(settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.AccentLight1)),
                ToHex(settings.GetColorValue(Windows.UI.ViewManagement.UIColorType.AccentDark1)));
        }
        catch (Exception ex)
        {
            // En equipos donde la proyección WinRT no está disponible se recurre al valor
            // que DWM guarda en el registro. Es menos rico pero nunca falta.
            _logger.LogDebug(ex, "UISettings no disponible; se lee el color de énfasis del registro.");

            var raw = ReadDword(DwmKey, "AccentColor", unchecked((int)0xFF0078D4));
            var color = FromAbgr(raw);
            return (color, Lighten(color, 0.25), Darken(color, 0.25));
        }
    }

    private bool ReadClientAreaAnimation()
    {
        var enabled = 1;
        if (!NativeMethods.SystemParametersInfo(NativeMethods.SPI_GETCLIENTAREAANIMATION, 0, ref enabled, 0))
        {
            _logger.LogDebug("SPI_GETCLIENTAREAANIMATION falló; se asumen animaciones activas.");
            return true;
        }

        return enabled != 0;
    }

    private double ReadTextScaleFactor()
    {
        try
        {
            return new Windows.UI.ViewManagement.UISettings().TextScaleFactor;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "TextScaleFactor no disponible; se asume 100 %.");
            return 1.0;
        }
    }

    private int ReadDword(string subKey, string valueName, int fallback)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(subKey);
            return key?.GetValue(valueName) is int value ? value : fallback;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo leer {Key}\\{Value}.", subKey, valueName);
            return fallback;
        }
    }

    private static string ToHex(Windows.UI.Color color) =>
        $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    /// <summary>DWM guarda el color de énfasis en formato ABGR, no ARGB.</summary>
    private static string FromAbgr(int value)
    {
        var a = (byte)((value >> 24) & 0xFF);
        var b = (byte)((value >> 16) & 0xFF);
        var g = (byte)((value >> 8) & 0xFF);
        var r = (byte)(value & 0xFF);
        return $"#{a:X2}{r:X2}{g:X2}{b:X2}";
    }

    private static string Lighten(string hex, double amount) => Blend(hex, 255, amount);

    private static string Darken(string hex, double amount) => Blend(hex, 0, amount);

    private static string Blend(string hex, int target, double amount)
    {
        var a = Convert.ToByte(hex.Substring(1, 2), 16);
        var r = Convert.ToByte(hex.Substring(3, 2), 16);
        var g = Convert.ToByte(hex.Substring(5, 2), 16);
        var b = Convert.ToByte(hex.Substring(7, 2), 16);

        byte Mix(byte channel) => (byte)Math.Clamp(channel + ((target - channel) * amount), 0, 255);

        return $"#{a:X2}{Mix(r):X2}{Mix(g):X2}{Mix(b):X2}";
    }
}
