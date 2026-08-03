using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Averigua qué proyecto tiene abierto una ventana de Visual Studio Code.
///
/// Hace falta porque el editor abre todas sus ventanas desde un mismo proceso lanzado con
/// <c>-n</c>: da igual que tengas cinco proyectos distintos, los cinco dicen exactamente lo
/// mismo si se les pregunta con qué arrancaron. Sin esto, reabrir cualquiera de ellos daba
/// una ventana vacía.
///
/// El camino son dos datos que sí distinguen una ventana de otra:
///
/// • **El título** dice el nombre de la carpeta —«app.py - ERP-DEEP - Visual Studio Code»—,
///   pero no dónde está.
/// • **El archivo de estado del editor** guarda la lista de carpetas abiertas con su ruta
///   completa, pero sin decir cuál es de qué ventana.
///
/// Cruzando los dos sale la ruta. Es una convención del editor, no una API: si un día
/// cambia el formato, esto deja de encontrar nada y todo lo demás sigue igual. Por eso
/// cualquier fallo se traga y se devuelve <c>null</c>.
/// </summary>
public sealed class VsCodeWorkspaceReader : IWorkspaceHintReader
{
    /// <summary>
    /// Cada sabor del editor guarda su estado en su propia carpeta, y el nombre del proceso
    /// es lo que los distingue.
    /// </summary>
    private static readonly Dictionary<string, string> Flavours = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Code"] = "Code",
        ["Code - Insiders"] = "Code - Insiders",
        ["VSCodium"] = "VSCodium",
    };

    private readonly ILogger<VsCodeWorkspaceReader> _logger;

    /// <summary>
    /// Carpetas abiertas leídas la última vez, con la fecha del archivo del que salieron.
    ///
    /// El archivo pasa de los treinta kilobytes y esto se consulta en cada comprobación de
    /// estado, así que se relee solo cuando el editor lo ha tocado.
    /// </summary>
    private readonly Dictionary<string, (DateTime Stamp, List<string> Folders)> _cache = new(StringComparer.OrdinalIgnoreCase);

    private readonly object _lock = new();

    public VsCodeWorkspaceReader(ILogger<VsCodeWorkspaceReader> logger) => _logger = logger;

    public string? LaunchArgumentFor(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        if (!Flavours.TryGetValue(window.ProcessName ?? string.Empty, out var flavour))
        {
            return null;
        }

        if (EditorTitle.WorkspaceNameOf(window.Title) is not { Length: > 0 } name)
        {
            return null;
        }

        try
        {
            var candidates = OpenFolders(flavour)
                .Where(uri => string.Equals(WorkspaceUri.NameOf(uri), name, StringComparison.OrdinalIgnoreCase))
                .ToList();

            // Con varias carpetas del mismo nombre —dos contenedores con su «html», por
            // ejemplo— decide lo que el título dice entre corchetes. Si aun así no distingue,
            // se toma la primera: es mejor abrir una parecida que no abrir nada.
            var detail = EditorTitle.DetailOf(window.Title);

            var folder = candidates
                .OrderByDescending(uri => WorkspaceUri.Score(uri, detail))
                .FirstOrDefault();

            if (folder is null)
            {
                _logger.LogDebug("«{Name}» no aparece entre las carpetas abiertas de {Flavour}.", name, flavour);
                return null;
            }

            return WorkspaceUri.LaunchArgumentOf(folder);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo leer el estado de {Flavour}.", flavour);
            return null;
        }
    }

    /// <summary>
    /// Las carpetas que el editor tiene abiertas ahora mismo.
    ///
    /// Se leen de la lista de copias de seguridad y no de la de ventanas: aquella la
    /// mantiene al día mientras trabaja, para poder recuperar lo no guardado, mientras que
    /// la otra se escribe sobre todo al salir. Se toman las dos por si acaso, sin repetir.
    /// </summary>
    private List<string> OpenFolders(string flavour)
    {
        var file = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            flavour,
            "User",
            "globalStorage",
            "storage.json");

        if (!File.Exists(file))
        {
            return [];
        }

        var stamp = File.GetLastWriteTimeUtc(file);

        lock (_lock)
        {
            if (_cache.TryGetValue(flavour, out var cached) && cached.Stamp == stamp)
            {
                return cached.Folders;
            }
        }

        var folders = ReadFolders(file);

        lock (_lock)
        {
            _cache[flavour] = (stamp, folders);
        }

        return folders;
    }

    private static List<string> ReadFolders(string file)
    {
        using var stream = new FileStream(
            file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        using var json = JsonDocument.Parse(stream);

        var folders = new List<string>();
        var root = json.RootElement;

        if (root.TryGetProperty("backupWorkspaces", out var backups)
            && backups.TryGetProperty("folders", out var list)
            && list.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in list.EnumerateArray())
            {
                if (entry.TryGetProperty("folderUri", out var uri)
                    && uri.GetString() is { Length: > 0 } value)
                {
                    folders.Add(value);
                }
            }
        }

        if (root.TryGetProperty("windowsState", out var windows)
            && windows.TryGetProperty("openedWindows", out var opened)
            && opened.ValueKind == JsonValueKind.Array)
        {
            foreach (var entry in opened.EnumerateArray())
            {
                if (entry.TryGetProperty("folder", out var uri)
                    && uri.GetString() is { Length: > 0 } value
                    && !folders.Contains(value, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Add(value);
                }
            }
        }

        return folders;
    }
}
