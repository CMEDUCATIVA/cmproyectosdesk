using System.IO;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Reconstruye el vínculo entre un recurso guardado y su ventana actual (§10).
///
/// La estrategia va de lo más fiable a lo menos, y se detiene en cuanto algo encaja de
/// verdad:
///
/// 1. El handle guardado sigue vivo <em>y</em> pertenece al mismo programa. Comprobar lo
///    segundo es imprescindible: Windows reutiliza los handles, y sin esa verificación
///    CMPROYECTOSDESK acabaría minimizando la ventana de otra aplicación.
/// 2. En una ventana vinculada, la que más se parece al título que se guardó.
/// 3. Hay una ventana del mismo programa cuyo título contiene el nombre del documento.
/// 4. Hay una única ventana de ese programa, y el título se parece al que se guardó.
///
/// Cada nivel se etiqueta con su grado de certeza para que quien decida —cerrar, por
/// ejemplo— pueda exigir más seguridad que quien solo quiere pintar un punto de color.
/// </summary>
public sealed class WindowMatchingService : IWindowMatcher
{
    private readonly IWindowScanner _scanner;
    private readonly IWorkspaceHintReader _workspaces;
    private readonly ILogger<WindowMatchingService> _logger;

    public WindowMatchingService(
        IWindowScanner scanner,
        IWorkspaceHintReader workspaces,
        ILogger<WindowMatchingService> logger)
    {
        _scanner = scanner;
        _workspaces = workspaces;
        _logger = logger;
    }

    public OpenResourceMatch? Match(
        WorkspaceResource resource, IReadOnlyList<WindowReference>? snapshot = null)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var windows = snapshot ?? _scanner.GetWindows();

        // Una página y un grupo se reconocen **solo** por su ventana, la que se guardó al
        // vincularlos. Los niveles de parecido de abajo buscan «otra ventana del mismo
        // programa», y para una página eso es cualquier ventana del navegador: al cerrar la
        // suya, la fila seguiría diciendo «Abierto» señalando una ventana ajena y el clic la
        // minimizaría. Sin su ventana, están cerradas, que es la verdad.
        if (resource.ResourceType is ResourceType.WebPage or ResourceType.TabGroup)
        {
            return MatchByStoredHandle(resource, windows);
        }

        // Un proyecto de editor se reconoce por **el proyecto que muestra la ventana**, no
        // por el editor.
        //
        // Es el mismo problema que con las páginas, y peor: un editor tiene cinco proyectos
        // abiertos en cinco ventanas del mismo programa. Los niveles de parecido de abajo se
        // conforman con «una ventana de ese programa», así que la fila decía «Abierto»
        // señalando el proyecto de otra, y el clic minimizaba aquella en vez de abrir la
        // suya. Aquí se puede preguntar exactamente qué proyecto tiene cada ventana, así que
        // se pregunta: la que muestre este proyecto, o ninguna.
        if (WorkspaceArgumentOf(resource) is { Length: > 0 } expected)
        {
            return MatchByWorkspace(expected, windows);
        }

        return MatchByStoredHandle(resource, windows)
               ?? MatchByWindowTitle(resource, windows)
               ?? MatchByDocumentTitle(resource, windows)
               ?? MatchBySoleInstance(resource, windows);
    }

    /// <summary>Nivel 1: el handle guardado sigue siendo el mismo programa.</summary>
    /// <summary>
    /// Lo que habría que pasarle al editor para volver a abrir este recurso, si el recurso es
    /// un proyecto de editor. Es también la huella con la que se le reconoce entre ventanas.
    /// </summary>
    private static string? WorkspaceArgumentOf(WorkspaceResource resource)
    {
        // Un proyecto remoto guarda la orden entera porque no tiene ruta local.
        if (!string.IsNullOrWhiteSpace(resource.Arguments)
            && resource.Arguments.StartsWith("--folder-uri", StringComparison.OrdinalIgnoreCase))
        {
            return resource.Arguments;
        }

        return resource.ResourceType == ResourceType.VsCodeProject
               && !string.IsNullOrWhiteSpace(resource.Path)
            ? $"\"{resource.Path}\""
            : null;
    }

    private OpenResourceMatch? MatchByWorkspace(string expected, IReadOnlyList<WindowReference> windows)
    {
        foreach (var window in windows)
        {
            if (string.Equals(
                    _workspaces.LaunchArgumentFor(window), expected, StringComparison.OrdinalIgnoreCase))
            {
                return ToMatch(window, MatchConfidence.Exact);
            }
        }

        _logger.LogDebug("Ninguna ventana muestra {Expected}: el proyecto está cerrado.", expected);
        return null;
    }

    private OpenResourceMatch? MatchByStoredHandle(
        WorkspaceResource resource, IReadOnlyList<WindowReference> windows)
    {
        if (resource.LastKnownWindowHandle is not { } stored || stored == 0)
        {
            return null;
        }

        var handle = (nint)stored;
        var window = windows.FirstOrDefault(w => w.Handle == handle);

        if (window is null)
        {
            return null;
        }

        // La comprobación que evita confundir ventanas: el handle puede haberse reciclado
        // para otra aplicación distinta desde la última vez.
        if (!string.IsNullOrEmpty(resource.LastKnownProcessName)
            && !string.Equals(window.ProcessName, resource.LastKnownProcessName, StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogDebug(
                "El handle {Handle} ahora pertenece a {Actual} y no a {Esperado}; se descarta.",
                handle,
                window.ProcessName,
                resource.LastKnownProcessName);

            return null;
        }

        return ToMatch(window, MatchConfidence.Exact);
    }

    /// <summary>
    /// Nivel 2: de todas las ventanas del programa, la que más se parece al título guardado.
    ///
    /// Este nivel existe porque el anterior deja de valer en cuanto la ventana se cierra y
    /// se vuelve a abrir: el identificador muere y hay que reconocerla por lo que se ve. En
    /// una ventana vinculada lo único que identifica *el trabajo* es su título —el proyecto
    /// de VS Code, el documento de Word, la carpeta del Explorador—, y de ahí se parte.
    ///
    /// La clave está en descartar las palabras que comparten todas las ventanas de ese
    /// programa. «Visual Studio Code» aparece en las cinco ventanas de VS Code: puntuar con
    /// ellas daría empate perfecto y se acabaría eligiendo la que estuviera al frente, que
    /// es justo lo que hacía que se abriera siempre la equivocada.
    /// </summary>
    private static OpenResourceMatch? MatchByWindowTitle(
        WorkspaceResource resource, IReadOnlyList<WindowReference> windows)
    {
        if (resource.ResourceType != ResourceType.OpenWindow
            || resource.LastKnownWindowTitle is not { Length: > 0 } saved)
        {
            return null;
        }

        var candidates = FilterByProcess(resource, windows).ToList();

        // Con una sola candidata no hay nada que distinguir: decide el último nivel, que
        // además comprueba que el título no desmienta la coincidencia.
        if (candidates.Count < 2)
        {
            return null;
        }

        var common = candidates
            .Select(c => Tokenize(c.Title))
            .Aggregate((accumulated, next) =>
            {
                accumulated.IntersectWith(next);
                return accumulated;
            });

        var distinctive = Tokenize(saved);
        distinctive.ExceptWith(common);

        if (distinctive.Count == 0)
        {
            // El título guardado no aporta nada propio. Pasa cuando dos ventanas se llaman
            // exactamente igual: son indistinguibles de verdad, no un fallo del criterio.
            // Si alguna coincide al pie de la letra, se toma la de delante: cualquiera de
            // ellas es «ese trabajo», y traer una es mejor que abrir una copia nueva.
            var identical = candidates
                .Where(c => string.Equals(c.Title, saved, StringComparison.OrdinalIgnoreCase))
                .OrderBy(c => c.Handle)
                .FirstOrDefault();

            return identical is null ? null : ToMatch(identical, MatchConfidence.Heuristic);
        }

        // El desempate es por identificador de ventana y **no** por profundidad. Es
        // arbitrario, pero es estable: la profundidad cambia cada vez que algo pasa al
        // frente, así que dos ventanas empatadas se turnaban de una comprobación a la
        // siguiente y el icono de la fila iba y venía entre «minimizar» y «restaurar» sin
        // que nadie tocara nada. Con un criterio que no depende del momento, la misma
        // situación da siempre la misma respuesta.
        var scored = candidates
            .Select(window => (Window: window, Score: CountShared(distinctive, window.Title)))
            .Where(entry => entry.Score > 0)
            .OrderByDescending(entry => entry.Score)
            .ThenBy(entry => entry.Window.Handle)
            .ToList();

        if (scored.Count == 0)
        {
            return null;
        }

        var best = scored[0];
        var tied = scored.Count > 1 && scored[1].Score == best.Score;

        // Con empate no hay forma de saber cuál era. Se toma la de delante, pero con la
        // confianza rebajada: eso basta para restaurarla y evita que un cierre se lleve por
        // delante la ventana equivocada.
        var confidence = !tied && best.Score * 2 >= distinctive.Count
            ? MatchConfidence.Strong
            : MatchConfidence.Heuristic;

        return ToMatch(best.Window, confidence);
    }

    private static int CountShared(HashSet<string> wanted, string title)
    {
        var tokens = Tokenize(title);
        return wanted.Count(tokens.Contains);
    }

    /// <summary>Nivel 3: mismo programa y el documento aparece en el título.</summary>
    private static OpenResourceMatch? MatchByDocumentTitle(
        WorkspaceResource resource, IReadOnlyList<WindowReference> windows)
    {
        // En una ventana vinculada, «Path» guarda el ejecutable y no un documento. Tratarlo
        // como nombre de documento hacía que «Code» apareciera en el título de todas las
        // ventanas de VS Code y se devolviera la que estuviera al frente.
        if (resource.ResourceType == ResourceType.OpenWindow)
        {
            return null;
        }

        var documentName = resource.Path is { Length: > 0 } path
            ? Path.GetFileNameWithoutExtension(path)
            : null;

        if (string.IsNullOrEmpty(documentName))
        {
            return null;
        }

        var candidates = FilterByProcess(resource, windows)
            .Where(w => w.Title.Contains(documentName, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // Si hay varias ventanas con el mismo documento en el título, no se elige a ciegas:
        // se toma la que esté más al frente, que es la que el usuario estaba usando.
        var best = candidates.OrderBy(w => w.ZOrder).FirstOrDefault();

        return best is null ? null : ToMatch(best, MatchConfidence.Strong);
    }

    /// <summary>Nivel 4: solo hay una ventana de ese programa.</summary>
    private static OpenResourceMatch? MatchBySoleInstance(
        WorkspaceResource resource, IReadOnlyList<WindowReference> windows)
    {
        var candidates = FilterByProcess(resource, windows).ToList();

        if (candidates.Count != 1)
        {
            return null;
        }

        var window = candidates[0];

        // Con un único candidato el título aún puede desmentir la coincidencia: si el
        // guardado y el actual no se parecen en nada, es mejor declararlo desvinculado.
        if (!string.IsNullOrEmpty(resource.LastKnownWindowTitle)
            && !TitlesLookRelated(resource.LastKnownWindowTitle, window.Title))
        {
            return null;
        }

        return ToMatch(window, MatchConfidence.Heuristic);
    }

    private static IEnumerable<WindowReference> FilterByProcess(
        WorkspaceResource resource, IReadOnlyList<WindowReference> windows)
    {
        var executable = resource.ExecutablePath ?? resource.LastKnownProcessName;

        if (string.IsNullOrWhiteSpace(executable))
        {
            return Array.Empty<WindowReference>();
        }

        var name = Path.GetFileNameWithoutExtension(executable);

        return windows.Where(w =>
            string.Equals(w.ProcessName, name, StringComparison.OrdinalIgnoreCase)
            || (w.ExecutablePath is { Length: > 0 } path && PathNormalizer.AreSame(path, executable)));
    }

    /// <summary>
    /// Dos títulos «se parecen» si comparten alguna palabra significativa. Es deliberadamente
    /// laxo: los programas cambian el título al abrir otro documento o al modificarlo, y una
    /// comparación estricta rompería el vínculo en cuanto el usuario escribe algo.
    /// </summary>
    private static bool TitlesLookRelated(string saved, string current)
    {
        var savedWords = Tokenize(saved);
        var currentWords = Tokenize(current);

        return savedWords.Count == 0 || currentWords.Count == 0 || savedWords.Overlaps(currentWords);
    }

    private static HashSet<string> Tokenize(string title) =>
        title.Split([' ', '-', '—', '|', '·', ':'], StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim())
            .Where(w => w.Length > 3)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static OpenResourceMatch ToMatch(WindowReference window, MatchConfidence confidence) =>
        new()
        {
            WindowHandle = window.Handle,
            ProcessId = window.ProcessId,
            WindowTitle = window.Title,
            Confidence = confidence,
        };
}
