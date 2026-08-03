using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Observa la configuración visual de Windows y avisa cuando cambia (§3). La
/// implementación vive en CMPROYECTOSDESK.WindowsIntegration porque necesita mensajes de ventana.
/// </summary>
public interface IThemeWatcher : IDisposable
{
    /// <summary>Última fotografía conocida del tema. Nunca es <c>null</c> tras <see cref="Start"/>.</summary>
    ThemeSnapshot Current { get; }

    /// <summary>Se dispara en el hilo de interfaz cada vez que Windows cambia algo visual.</summary>
    event EventHandler<ThemeSnapshot>? ThemeChanged;

    /// <summary>
    /// Empieza a escuchar. Necesita el handle de una ventana ya creada para recibir
    /// WM_SETTINGCHANGE, WM_THEMECHANGED y WM_DWMCOLORIZATIONCOLORCHANGED.
    /// </summary>
    void Start(nint windowHandle);
}
