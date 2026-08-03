namespace CMPROYECTOSDESK.Domain;

/// <summary>Navegador instalado en el equipo (§14).</summary>
public sealed record BrowserInfo
{
    /// <summary>Clave estable con la que se guarda la preferencia, por ejemplo <c>chrome</c>.</summary>
    public required string Key { get; init; }

    /// <summary>Nombre para mostrar, tal y como lo registra el propio navegador.</summary>
    public required string DisplayName { get; init; }

    public required string ExecutablePath { get; init; }

    /// <summary>Está basado en Chromium, así que admite <c>--profile-directory</c> y <c>--app</c>.</summary>
    public required bool IsChromium { get; init; }

    /// <summary>Es el navegador predeterminado del sistema.</summary>
    public bool IsDefault { get; init; }

    /// <summary>Clave reservada para «usar el navegador predeterminado de Windows».</summary>
    public const string SystemDefaultKey = "";
}
