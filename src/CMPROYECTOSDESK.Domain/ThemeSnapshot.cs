namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Fotografía de la configuración visual de Windows en un instante (§3). El observador
/// del tema emite una instancia nueva cada vez que el usuario cambia algo, y la interfaz
/// se reconstruye a partir de ella sin reiniciar la aplicación.
/// </summary>
public sealed record ThemeSnapshot
{
    /// <summary>Modo de las aplicaciones (no el de la barra de tareas).</summary>
    public required bool IsDarkMode { get; init; }

    /// <summary>Modo del sistema: barra de tareas y menú Inicio.</summary>
    public required bool IsSystemDarkMode { get; init; }

    /// <summary>Color de énfasis en formato #AARRGGBB.</summary>
    public required string AccentColor { get; init; }

    /// <summary>Variante clara del color de énfasis, para textos y bordes sobre fondo oscuro.</summary>
    public required string AccentLight { get; init; }

    /// <summary>Variante oscura del color de énfasis, para fondos sobre superficie clara.</summary>
    public required string AccentDark { get; init; }

    /// <summary>El usuario tiene activados los efectos de transparencia.</summary>
    public required bool TransparencyEnabled { get; init; }

    /// <summary>Contraste alto activo: se eliminan transparencias y sombras (§3).</summary>
    public required bool HighContrast { get; init; }

    /// <summary>Las animaciones del sistema están habilitadas.</summary>
    public required bool AnimationsEnabled { get; init; }

    /// <summary>Escala de texto de accesibilidad, 1.0 = 100 %.</summary>
    public required double TextScaleFactor { get; init; }

    /// <summary>Los efectos de fondo acrílico están disponibles en esta versión de Windows.</summary>
    public required bool AcrylicSupported { get; init; }

    /// <summary>Las esquinas redondeadas nativas de DWM están disponibles (solo Windows 11).</summary>
    public required bool NativeRoundedCornersSupported { get; init; }
}
