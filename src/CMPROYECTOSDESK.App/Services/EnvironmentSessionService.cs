using System.IO;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application;

namespace CMPROYECTOSDESK.App.Services;

/// <summary>
/// La sesión del usuario en el entorno común de datos.
///
/// El inicio de sesión se hace en un navegador incrustado (WebView2) y su rastro —cookies,
/// almacenamiento local, caché— vive en una carpeta propia bajo los datos de la
/// aplicación. Eso tiene dos consecuencias buenas: la sesión sobrevive a cerrar CMPROYECTOSDESK
/// sin que haya que guardar ninguna contraseña, y cerrar sesión es sencillamente borrar
/// esa carpeta.
///
/// CMPROYECTOSDESK no ve nunca las credenciales: las escribe el usuario en la página del entorno,
/// igual que en su navegador de siempre.
/// </summary>
public sealed class EnvironmentSessionService
{
    private readonly ILogger<EnvironmentSessionService> _logger;

    public EnvironmentSessionService(ILogger<EnvironmentSessionService> logger)
    {
        _logger = logger;
    }

    /// <summary>Carpeta de datos del navegador incrustado.</summary>
    public string UserDataFolder { get; } = Path.Combine(CMPROYECTOSDESKPaths.DataDirectory, "sesion-entorno");

    /// <summary>
    /// Hay rastro de una sesión anterior. No garantiza que siga siendo válida —el servidor
    /// puede haberla caducado—, solo que no hace falta pedirla de entrada: si ya no vale,
    /// el propio entorno mostrará su pantalla de acceso.
    /// </summary>
    public bool HasSession => Directory.Exists(UserDataFolder)
                              && Directory.EnumerateFileSystemEntries(UserDataFolder).Any();

    /// <summary>
    /// Cierra la sesión borrando la carpeta del navegador incrustado.
    ///
    /// Devuelve <c>false</c> si algún archivo estaba en uso: pasa cuando queda abierta la
    /// ventana del entorno, y entonces lo correcto es avisar al usuario en vez de dejarle
    /// creer que ha cerrado sesión.
    /// </summary>
    public bool SignOut()
    {
        if (!Directory.Exists(UserDataFolder))
        {
            return true;
        }

        try
        {
            Directory.Delete(UserDataFolder, recursive: true);
            _logger.LogInformation("Sesión del entorno cerrada: carpeta del navegador borrada.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo borrar la carpeta de sesión del entorno.");
            return false;
        }
    }
}
