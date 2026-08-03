using System.IO;
using Microsoft.Extensions.Logging;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Pregunta al Explorador que carpeta muestra una de sus ventanas.
///
/// Es automatizacion COM tardia a proposito: enlazar la biblioteca de tipos del shell
/// ataria el proyecto a una version concreta de Windows sin ganar nada.
/// </summary>
public sealed class ExplorerFolderReader
{
    private readonly ILogger<ExplorerFolderReader> _logger;

    public ExplorerFolderReader(ILogger<ExplorerFolderReader> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Carpeta que muestra una ventana del Explorador, preguntándoselo al shell.
    ///
    /// Es la misma vía que usa la detección de duplicados, pero al revés: allí se busca la
    /// ventana que muestra una carpeta y aquí la carpeta que muestra una ventana.
    /// </summary>
    public string? FolderOf(nint handle)
    {
        object? shell = null;

        try
        {
            var shellType = Type.GetTypeFromProgID("Shell.Application");
            if (shellType is null)
            {
                return null;
            }

            shell = Activator.CreateInstance(shellType);
            if (shell is null)
            {
                return null;
            }

            dynamic windows = ((dynamic)shell).Windows();

            foreach (dynamic window in windows)
            {
                try
                {
                    if ((nint)(long)window.HWND != handle)
                    {
                        continue;
                    }

                    string locationUrl = window.LocationURL;

                    // Las ventanas de Internet Explorer también salen aquí; se distinguen
                    // porque su dirección no es una ruta del disco.
                    if (string.IsNullOrEmpty(locationUrl)
                        || !Uri.TryCreate(locationUrl, UriKind.Absolute, out var uri)
                        || !uri.IsFile)
                    {
                        return null;
                    }

                    var path = uri.LocalPath;
                    return Directory.Exists(path) ? path : null;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Ventana del Explorador ilegible al identificarla.");
                }
            }

            return null;
        }
        finally
        {
            if (shell is not null)
            {
                System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell);
            }
        }
    }
}
