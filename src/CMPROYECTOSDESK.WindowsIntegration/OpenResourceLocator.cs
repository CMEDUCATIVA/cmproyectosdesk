using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Busca instancias ya abiertas de un recurso para no duplicarlas (§13).
///
/// Cada tipo se resuelve por la vía más fiable que exista:
///
/// • Carpetas: se le pregunta al propio Explorador mediante su automatización, que devuelve
///   la ruta real de cada ventana. Es exacto.
/// • Aplicaciones: se comparan los ejecutables de los procesos vivos. Exacto para saber si
///   el programa está corriendo.
/// • Documentos: se busca un proceso cuyo título de ventana contenga el nombre del archivo.
///   Es una heurística y se marca como tal.
/// • Páginas web: no se intenta aquí. Una pestaña no es una ventana, y prometer una
///   detección que no se puede sostener sería peor que no ofrecerla (§14).
/// </summary>
public sealed class OpenResourceLocator : IOpenResourceLocator
{
    private readonly ILogger<OpenResourceLocator> _logger;

    public OpenResourceLocator(ILogger<OpenResourceLocator> logger)
    {
        _logger = logger;
    }

    public bool TargetExists(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        return resource.ResourceType switch
        {
            // Una dirección web siempre se considera alcanzable: comprobarla exigiría salir
            // a la red, y CMPROYECTOSDESK tiene que funcionar sin conexión.
            ResourceType.WebPage or ResourceType.TabGroup => true,

            ResourceType.Folder or ResourceType.VsCodeProject =>
                !string.IsNullOrWhiteSpace(resource.Path) && Directory.Exists(resource.Path),

            _ => !string.IsNullOrWhiteSpace(resource.Path) && File.Exists(resource.Path),
        };
    }

    public Task<OpenResourceMatch?> FindAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        // La búsqueda toca COM y la lista de procesos: se saca del hilo de interfaz para
        // que el panel no se congele mientras tanto (§30).
        return Task.Run(() => Find(resource), cancellationToken);
    }

    private OpenResourceMatch? Find(WorkspaceResource resource) => resource.ResourceType switch
    {
        ResourceType.Folder or ResourceType.VsCodeProject => FindExplorerWindow(resource.Path),
        ResourceType.Application or ResourceType.CustomCommand => FindRunningApplication(resource),
        ResourceType.WebPage or ResourceType.TabGroup => null,
        _ => FindDocumentWindow(resource.Path),
    };

    /// <summary>
    /// Pregunta al Explorador qué carpetas tiene abiertas. Es automatización COM tardía a
    /// propósito: enlazar la biblioteca de tipos del shell ataría el proyecto a una versión
    /// concreta de Windows sin ganar nada.
    /// </summary>
    private OpenResourceMatch? FindExplorerWindow(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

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
                    // El shell devuelve también ventanas de Internet Explorer; solo
                    // interesan las del Explorador de archivos.
                    string fullName = window.FullName;
                    if (!fullName.EndsWith("explorer.exe", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }

                    string locationUrl = window.LocationURL;
                    if (string.IsNullOrEmpty(locationUrl))
                    {
                        continue;
                    }

                    var windowPath = new Uri(locationUrl).LocalPath;
                    if (!PathNormalizer.AreSame(windowPath, path))
                    {
                        continue;
                    }

                    var handle = (nint)(long)window.HWND;

                    return new OpenResourceMatch
                    {
                        WindowHandle = handle,
                        ProcessId = GetProcessId(handle),
                        WindowTitle = SafeTitle(window),
                        Confidence = MatchConfidence.Exact,
                    };
                }
                catch (Exception ex)
                {
                    // Una ventana puede cerrarse justo mientras se recorre la lista; eso no
                    // debe abortar la búsqueda en las demás.
                    _logger.LogDebug(ex, "Ventana del Explorador ilegible durante la búsqueda.");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo consultar al Explorador por sus ventanas abiertas.");
        }
        finally
        {
            if (shell is not null && System.Runtime.InteropServices.Marshal.IsComObject(shell))
            {
                System.Runtime.InteropServices.Marshal.ReleaseComObject(shell);
            }
        }

        return null;
    }

    private OpenResourceMatch? FindRunningApplication(WorkspaceResource resource)
    {
        var executable = resource.ExecutablePath ?? resource.Path;
        if (string.IsNullOrWhiteSpace(executable))
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(executable);

        foreach (var process in SafeGetProcessesByName(name))
        {
            try
            {
                if (process.MainWindowHandle == nint.Zero)
                {
                    continue;
                }

                return new OpenResourceMatch
                {
                    WindowHandle = process.MainWindowHandle,
                    ProcessId = process.Id,
                    WindowTitle = process.MainWindowTitle,
                    Confidence = MatchConfidence.Strong,
                };
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Proceso {Name} ilegible.", name);
            }
            finally
            {
                process.Dispose();
            }
        }

        return null;
    }

    /// <summary>
    /// Busca una ventana cuyo título contenga el nombre del documento. Word, Excel, los
    /// visores de PDF y los editores de texto ponen el nombre del archivo en el título, así
    /// que funciona casi siempre; pero es una pista, no una certeza, y se marca como tal.
    /// </summary>
    private OpenResourceMatch? FindDocumentWindow(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        var fileName = Path.GetFileNameWithoutExtension(path);
        if (string.IsNullOrEmpty(fileName))
        {
            return null;
        }

        foreach (var process in SafeGetProcesses())
        {
            try
            {
                var title = process.MainWindowTitle;

                if (process.MainWindowHandle != nint.Zero
                    && title.Contains(fileName, StringComparison.OrdinalIgnoreCase))
                {
                    return new OpenResourceMatch
                    {
                        WindowHandle = process.MainWindowHandle,
                        ProcessId = process.Id,
                        WindowTitle = title,
                        Confidence = MatchConfidence.Heuristic,
                    };
                }
            }
            catch
            {
                // Los procesos del sistema niegan el acceso a sus datos; se ignoran.
            }
            finally
            {
                process.Dispose();
            }
        }

        return null;
    }

    private static int GetProcessId(nint handle)
    {
        Native.NativeMethods.GetWindowThreadProcessId(handle, out var processId);
        return (int)processId;
    }

    private static string? SafeTitle(dynamic window)
    {
        try
        {
            return window.LocationName as string;
        }
        catch
        {
            return null;
        }
    }

    private Process[] SafeGetProcessesByName(string name)
    {
        try
        {
            return Process.GetProcessesByName(name);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo enumerar los procesos «{Name}».", name);
            return Array.Empty<Process>();
        }
    }

    private Process[] SafeGetProcesses()
    {
        try
        {
            return Process.GetProcesses();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo enumerar los procesos del sistema.");
            return Array.Empty<Process>();
        }
    }
}
