using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Construye recursos a partir de lo que el usuario suelta o elige (§6).
///
/// La clasificación es por extensión y no por la aplicación asociada del sistema, a
/// propósito: un .docx sigue siendo un documento de Word aunque en este equipo lo abra
/// LibreOffice, y el tipo determina el icono y el comportamiento de CMPROYECTOSDESK, no quién lo abre.
/// </summary>
public static class ResourceFactory
{
    private static readonly Dictionary<string, ResourceType> TypesByExtension =
        new(StringComparer.OrdinalIgnoreCase)
        {
            [".doc"] = ResourceType.WordDocument,
            [".docx"] = ResourceType.WordDocument,
            [".docm"] = ResourceType.WordDocument,
            [".dot"] = ResourceType.WordDocument,
            [".dotx"] = ResourceType.WordDocument,
            [".rtf"] = ResourceType.WordDocument,
            [".odt"] = ResourceType.WordDocument,

            [".xls"] = ResourceType.ExcelWorkbook,
            [".xlsx"] = ResourceType.ExcelWorkbook,
            [".xlsm"] = ResourceType.ExcelWorkbook,
            [".xlsb"] = ResourceType.ExcelWorkbook,
            [".csv"] = ResourceType.ExcelWorkbook,
            [".ods"] = ResourceType.ExcelWorkbook,

            [".ppt"] = ResourceType.PowerPointPresentation,
            [".pptx"] = ResourceType.PowerPointPresentation,
            [".pptm"] = ResourceType.PowerPointPresentation,
            [".odp"] = ResourceType.PowerPointPresentation,

            [".pdf"] = ResourceType.PdfDocument,

            [".exe"] = ResourceType.Application,
            [".com"] = ResourceType.Application,
            [".msi"] = ResourceType.Application,
            [".lnk"] = ResourceType.Application,
            [".appref-ms"] = ResourceType.Application,

            [".bat"] = ResourceType.CustomCommand,
            [".cmd"] = ResourceType.CustomCommand,
            [".ps1"] = ResourceType.CustomCommand,
        };

    /// <summary>Extensiones que delatan un proyecto de código en vez de una carpeta normal.</summary>
    private static readonly string[] CodeProjectMarkers =
        [".sln", ".csproj", ".code-workspace", "package.json"];

    /// <summary>
    /// Crea el recurso adecuado para una ruta del disco. <paramref name="isDirectory"/> se
    /// recibe en vez de consultarse aquí para que la clase siga siendo comprobable sin
    /// tocar el sistema de archivos.
    /// </summary>
    public static WorkspaceResource FromPath(string path, bool isDirectory, bool looksLikeCodeProject = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var normalized = PathNormalizer.Normalize(path);

        if (isDirectory)
        {
            return new WorkspaceResource
            {
                ResourceType = looksLikeCodeProject ? ResourceType.VsCodeProject : ResourceType.Folder,
                Path = normalized,
            };
        }

        var extension = System.IO.Path.GetExtension(normalized);
        var type = TypesByExtension.GetValueOrDefault(extension, ResourceType.GenericFile);

        var resource = new WorkspaceResource
        {
            ResourceType = type,
            Path = normalized,
        };

        // Un ejecutable arrancará desde su propia carpeta, que es lo que espera casi
        // cualquier programa que busque archivos junto a sí mismo.
        if (type is ResourceType.Application or ResourceType.CustomCommand)
        {
            resource.ExecutablePath = normalized;
            resource.WorkingDirectory = System.IO.Path.GetDirectoryName(normalized);
        }

        return resource;
    }

    /// <summary>Crea un recurso de página web (§14).</summary>
    public static WorkspaceResource FromUrl(
        string url,
        string? preferredBrowser = null,
        string? profile = null,
        bool privateWindow = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        return new WorkspaceResource
        {
            ResourceType = ResourceType.WebPage,
            Url = UrlNormalizer.Normalize(url),
            PreferredApplication = preferredBrowser,
            BrowserProfile = profile,

            // El modo privado viaja con el recurso, no con la llamada: es una propiedad de
            // lo vinculado —«esta página se abre sin sesión»— y tiene que sobrevivir al
            // reinicio igual que la dirección.
            OpenInPrivateWindow = privateWindow,
        };
    }

    /// <summary>
    /// Crea un recurso de grupo de pestañas: una ventana de navegador entera (§14).
    ///
    /// La primera dirección se guarda además como la del recurso. Así el resto del programa
    /// —el estado, la búsqueda, la información emergente— trata el grupo como una página
    /// cualquiera y no hace falta que nadie más sepa que existen los grupos.
    /// </summary>
    public static WorkspaceResource FromTabGroup(
        IEnumerable<string> urls,
        string? preferredBrowser = null,
        string? profile = null,
        bool privateWindow = false)
    {
        ArgumentNullException.ThrowIfNull(urls);

        var direcciones = urls
            .Where(u => !string.IsNullOrWhiteSpace(u))
            .Select(UrlNormalizer.Normalize)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (direcciones.Count == 0)
        {
            throw new ArgumentException("Un grupo necesita al menos una dirección.", nameof(urls));
        }

        return new WorkspaceResource
        {
            ResourceType = ResourceType.TabGroup,
            Url = direcciones[0],
            TabUrls = direcciones,
            PreferredApplication = preferredBrowser,
            BrowserProfile = profile,
            OpenInPrivateWindow = privateWindow,
        };
    }

    /// <summary>
    /// Crea un recurso a partir de una ventana abierta (§16).
    ///
    /// Se guarda el ejecutable y no solo el identificador de la ventana: ese identificador
    /// muere al cerrar la aplicación, y el ejecutable es lo que permite volver a abrirla
    /// mañana (§10).
    /// </summary>
    public static WorkspaceResource FromWindow(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        return new WorkspaceResource
        {
            ResourceType = ResourceType.OpenWindow,
            Path = window.ExecutablePath,
            ExecutablePath = window.ExecutablePath,
            LastKnownWindowHandle = window.Handle,
            LastKnownProcessId = window.ProcessId,
            LastKnownProcessName = window.ProcessName,
            LastKnownWindowTitle = window.Title,
            LastOpenedAt = DateTimeOffset.Now,
        };
    }

    /// <summary>
    /// Nombre propuesto para una ventana: su título sin el nombre del programa.
    ///
    /// Los programas cuelgan del título su propia marca, y «Informe.docx — Word» es peor
    /// etiqueta que «Informe.docx». Si al limpiarlo no quedara nada, se conserva el
    /// original: una fila sin nombre sería invisible en el panel.
    /// </summary>
    public static string SuggestWindowName(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        var title = window.Title?.Trim() ?? string.Empty;

        if (title.Length == 0)
        {
            return string.IsNullOrWhiteSpace(window.ProcessName) ? "Ventana" : window.ProcessName;
        }

        var process = window.ProcessName ?? string.Empty;

        if (process.Length == 0)
        {
            return title;
        }

        foreach (var separator in TitleSeparators)
        {
            // Por el último separador y no por el primero: los nombres de archivo llevan
            // guiones a menudo, y cortar por el primero dejaría «2026» en vez del documento.
            var index = title.LastIndexOf(separator, StringComparison.Ordinal);

            if (index <= 0)
            {
                continue;
            }

            if (IsApplicationName(title[(index + separator.Length)..].Trim(), process))
            {
                var cleaned = title[..index].Trim();
                return cleaned.Length > 0 ? cleaned : title;
            }
        }

        return title;
    }

    /// <summary>
    /// El texto que va tras el separador es el nombre del programa.
    ///
    /// Se compara en los dos sentidos porque el ejecutable y la marca rara vez coinciden:
    /// «Página — Google Chrome» lleva dentro el proceso <c>chrome</c>, pero «Informe — Word»
    /// va al revés, es el proceso <c>WINWORD</c> el que contiene la palabra del título. Sin
    /// la segunda comparación, todos los documentos de Office se quedaban con la marca
    /// pegada al nombre.
    ///
    /// La vuelta solo se admite a partir de cuatro letras: con menos, cualquier trozo corto
    /// del título podría aparecer por casualidad dentro del nombre del ejecutable.
    /// </summary>
    private static bool IsApplicationName(string tail, string process) =>
        tail.Length > 0
        && (tail.Contains(process, StringComparison.OrdinalIgnoreCase)
            || (tail.Length >= 4 && process.Contains(tail, StringComparison.OrdinalIgnoreCase)));

    /// <summary>Separadores con los que las aplicaciones añaden su nombre al título.</summary>
    private static readonly string[] TitleSeparators = [" - ", " — ", " – ", " | "];

    /// <summary>Crea un recurso de aplicación con argumentos y directorio de trabajo.</summary>
    public static WorkspaceResource FromApplication(
        string executablePath, string? arguments = null, string? workingDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(executablePath);

        var normalized = PathNormalizer.Normalize(executablePath);

        return new WorkspaceResource
        {
            ResourceType = ResourceType.Application,
            Path = normalized,
            ExecutablePath = normalized,
            Arguments = arguments,
            WorkingDirectory = workingDirectory ?? System.IO.Path.GetDirectoryName(normalized),
        };
    }

    /// <summary>
    /// Nombre inicial sugerido. Es solo el punto de partida: en cuanto el usuario lo cambia,
    /// el nombre personalizado manda y ya nunca se sobrescribe (§7).
    /// </summary>
    public static string SuggestName(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (resource.ResourceType == ResourceType.WebPage && resource.Url is { Length: > 0 } url)
        {
            return Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : url;
        }

        if (resource.Path is { Length: > 0 } path)
        {
            var name = System.IO.Path.GetFileName(path.TrimEnd(System.IO.Path.DirectorySeparatorChar));
            return string.IsNullOrEmpty(name) ? path : name;
        }

        return "Sin nombre";
    }

    /// <summary>Indica si el contenido de una carpeta la delata como proyecto de código.</summary>
    public static bool LooksLikeCodeProject(IEnumerable<string> fileNames)
    {
        ArgumentNullException.ThrowIfNull(fileNames);

        return fileNames.Any(f => CodeProjectMarkers.Any(marker =>
            f.EndsWith(marker, StringComparison.OrdinalIgnoreCase)));
    }
}
