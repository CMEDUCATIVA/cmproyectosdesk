using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Navegadores instalados en el equipo (§14).</summary>
public interface IBrowserCatalog
{
    /// <summary>
    /// Navegadores detectados, con el predeterminado marcado. La lista se lee del sistema:
    /// no se da por hecho que Edge o Chrome estén instalados.
    /// </summary>
    IReadOnlyList<BrowserInfo> GetInstalledBrowsers();

    /// <summary>Perfiles de un navegador basado en Chromium, si se pueden leer.</summary>
    IReadOnlyList<string> GetProfiles(BrowserInfo browser);
}
