using System.Windows.Automation;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Lo que se puede averiguar de un navegador desde fuera, por la capa de accesibilidad:
/// la direccion que muestra, cuantas pestanas tiene, las direcciones de todas ellas y si
/// la ventana es de incognito.
///
/// Todo lo que hay aqui es medido, no supuesto, y los numeros estan en cada sitio: la
/// profundidad a la que cuelga la barra de direcciones, lo que tarda una pestana en
/// repintarla y lo que cuesta el recorrido entero.
/// </summary>
public sealed class BrowserTabReader
{
    /// <summary>
    /// Cuanto se espera a la automatizacion de interfaz antes de rendirse.
    ///
    /// Al pedirle el arbol a un navegador basado en Chromium se despierta su capa de
    /// accesibilidad, y la primera vez puede tardar. Vincular una ventana tiene que ser
    /// inmediato, asi que si no contesta a tiempo se sigue sin la direccion.
    /// </summary>
    private static readonly TimeSpan AutomationBudget = TimeSpan.FromSeconds(2);

    /// <summary>
    /// Profundidad maxima al buscar la barra de direcciones.
    ///
    /// Medido en Chrome 150 sobre este equipo: la barra esta en el nivel 7, colgando de
    /// ventana, panel, panel, panel, panel, barra de herramientas y grupo. El primer intento
    /// se quedo en 6 y no la encontraba nunca. El recorrido sigue siendo barato porque no se
    /// entra en el contenido de la pagina, que es lo unico voluminoso.
    /// </summary>
    private const int MaxDepth = 10;

    private readonly ILogger<BrowserTabReader> _logger;

    public BrowserTabReader(ILogger<BrowserTabReader> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Cuántas pestañas tiene la ventana. Cero si no se pudo saber.
    ///
    /// Medido en este equipo con Chrome 150: la tira de pestañas está en el nivel 7 y cada
    /// pestaña cuelga de ella en el 8. Contarlas es barato —no se entra en el contenido de
    /// ninguna página—, y es lo único que hace falta para saber si hay algo que preguntar.
    /// </summary>
    public int CountTabs(nint handle)
    {
        try
        {
            var count = Task.Run(() =>
            {
                var root = AutomationElement.FromHandle(handle);
                return root is null ? 0 : TabStrip(root, 0)?.Count ?? 0;
            });

            return count.Wait(AutomationBudget) && count.IsCompletedSuccessfully ? count.Result : 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudieron contar las pestañas.");
            return 0;
        }
    }

    public IReadOnlyList<string> ReadAllTabs(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        try
        {
            var read = Task.Run(() => WalkTabs(window.Handle));

            // Presupuesto aparte y mucho más generoso que el de una lectura normal: aquí sí
            // se espera, porque el usuario lo ha pedido y sabe que tarda. Aun así hay tope:
            // un navegador que se atasque no puede dejar el panel colgado.
            if (!read.Wait(TabWalkBudget) || !read.IsCompletedSuccessfully)
            {
                _logger.LogInformation("La lectura de pestañas no terminó a tiempo.");
                return [];
            }

            return read.Result;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudieron leer las pestañas de la ventana.");
            return [];
        }
    }

    /// <summary>Lo que se le concede a recorrer una ventana entera de pestañas.</summary>
    private static readonly TimeSpan TabWalkBudget = TimeSpan.FromSeconds(60);

    /// <summary>
    /// Tope de pestañas que se leen de una ventana.
    ///
    /// Con cien pestañas abiertas —que las hay— el desfile duraría medio minuto largo y el
    /// vínculo dejaría de parecer una ayuda. Se leen las primeras y se avisa.
    /// </summary>
    public const int MaxTabs = 60;

    /// <summary>
    /// El desfile: selecciona cada pestaña, lee la barra de direcciones y al terminar deja
    /// puesta la que estaba.
    ///
    /// Devolver la pestaña original no es cortesía, es lo mínimo: quien vincula un grupo
    /// estaba trabajando en una de esas pestañas y no tiene por qué perderla de vista.
    /// </summary>
    private List<string> WalkTabs(nint handle)
    {
        var urls = new List<string>();
        var root = AutomationElement.FromHandle(handle);

        if (root is null || TabStrip(root, 0) is not { Count: > 0 } tabs)
        {
            return urls;
        }

        var original = tabs.FirstOrDefault(t =>
            t.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var p)
            && p is SelectionItemPattern selection
            && selection.Current.IsSelected);

        // La barra de direcciones se busca **una vez**. Buscarla en cada pestaña obligaba a
        // recorrer el árbol de la ventana cuarenta veces —ocho niveles cada vez— para acabar
        // siempre en el mismo elemento; es la misma barra, lo único que cambia es lo que
        // pone. Medido: con esto y con la espera de abajo, el desfile va al triple.
        var bar = FindAddressBar(root, 0);

        if (bar is null)
        {
            return urls;
        }

        var previous = ReadBar(bar);

        foreach (var tab in tabs.Take(MaxTabs))
        {
            if (!tab.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var pattern)
                || pattern is not SelectionItemPattern selectable)
            {
                continue;
            }

            try
            {
                selectable.Select();

                var text = WaitForNewAddress(bar, previous);
                previous = text;

                if (LooksLikeAddress(text) is { Length: > 0 } url
                    && !urls.Contains(url, StringComparer.OrdinalIgnoreCase))
                {
                    urls.Add(url);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Una pestaña no se dejó leer; se sigue con las demás.");
            }
        }

        if (original is not null
            && original.TryGetCurrentPattern(SelectionItemPattern.Pattern, out var back)
            && back is SelectionItemPattern restore)
        {
            try
            {
                restore.Select();
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "No se pudo devolver la pestaña que estaba activa.");
            }
        }

        _logger.LogInformation("Leídas {Count} pestañas de la ventana señalada.", urls.Count);
        return urls;
    }

    /// <summary>
    /// Espera a que la barra de direcciones deje de decir lo de la pestaña anterior.
    ///
    /// Antes se esperaba un tiempo fijo por si acaso, y era lo peor de los dos mundos:
    /// demasiado para las pestañas que contestan rápido —casi todas— y poco de fiar para las
    /// que tardan. Ahora se pregunta cada poco y se sigue en cuanto cambia.
    ///
    /// Si no cambia nunca es que la pestaña muestra la misma dirección que la anterior, cosa
    /// que pasa —dos pestañas del mismo tablero—; entonces se devuelve lo que haya, que es
    /// correcto, y el duplicado se descarta más adelante.
    /// </summary>
    private static string? WaitForNewAddress(AutomationElement bar, string? previous)
    {
        for (var waited = 0; waited < TabSettleBudget; waited += TabSettleStep)
        {
            var text = ReadBar(bar);

            if (!string.IsNullOrEmpty(text)
                && !string.Equals(text, previous, StringComparison.Ordinal))
            {
                return text;
            }

            Thread.Sleep(TabSettleStep);
        }

        return ReadBar(bar);
    }

    /// <summary>Lo más que se espera a que una pestaña conteste, en milisegundos.</summary>
    private const int TabSettleBudget = 400;

    /// <summary>Cada cuánto se vuelve a preguntar, en milisegundos.</summary>
    private const int TabSettleStep = 25;

    private static string? ReadBar(AutomationElement bar) =>
        bar.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern) && pattern is ValuePattern value
            ? value.Current.Value
            : null;

    /// <summary>
    /// La barra de direcciones de la ventana: el primer campo de edición cuyo contenido
    /// parece una dirección. Es el mismo recorrido que hace <see cref="FindUrl"/>, pero
    /// devolviendo el elemento en vez de su texto, para poder volver a preguntarle.
    /// </summary>
    private static AutomationElement? FindAddressBar(AutomationElement element, int depth)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        var walker = TreeWalker.ControlViewWalker;

        for (var child = walker.GetFirstChild(element);
             child is not null;
             child = walker.GetNextSibling(child))
        {
            if (Equals(child.Current.ControlType, ControlType.Edit)
                && child.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
                && pattern is ValuePattern value
                && LooksLikeAddress(value.Current.Value) is not null)
            {
                return child;
            }

            if (Equals(child.Current.ControlType, ControlType.Document))
            {
                continue;
            }

            if (FindAddressBar(child, depth + 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// La tira de pestañas de la ventana, si la tiene.
    ///
    /// Se busca por niveles y sin entrar en el contenido de las páginas, igual que la barra
    /// de direcciones: recorrer una web cargada son miles de elementos.
    /// </summary>
    private static List<AutomationElement>? TabStrip(AutomationElement element, int depth)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        var walker = TreeWalker.ControlViewWalker;

        for (var child = walker.GetFirstChild(element);
             child is not null;
             child = walker.GetNextSibling(child))
        {
            if (Equals(child.Current.ControlType, ControlType.Document))
            {
                continue;
            }

            if (Equals(child.Current.ControlType, ControlType.Tab))
            {
                var tabs = new List<AutomationElement>();

                for (var tab = walker.GetFirstChild(child);
                     tab is not null;
                     tab = walker.GetNextSibling(tab))
                {
                    if (Equals(tab.Current.ControlType, ControlType.TabItem))
                    {
                        tabs.Add(tab);
                    }
                }

                return tabs;
            }

            if (TabStrip(child, depth + 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Decide si la ventana del navegador es de incógnito o InPrivate.
    ///
    /// Medido en este equipo con Chrome 150: el título que da Windows es
    /// «about:blank - Google Chrome», sin ninguna pista; el mismo ventana por automatización
    /// se llama «about:blank - Google Chrome (incógnito)». O sea que la marca existe, pero
    /// solo por ahí.
    ///
    /// Y se compara con el título en vez de buscar la palabra en todo el nombre, que es lo
    /// que evita el falso positivo evidente: una página titulada «Private Equity» lleva la
    /// palabra dentro y no tiene nada de privada. Lo que se mira es únicamente **lo que la
    /// automatización añade** al título, que es donde el navegador pone su marca.
    /// </summary>
    public bool IsPrivateWindow(WindowReference window)
    {
        try
        {
            var read = Task.Run(() => AutomationElement.FromHandle(window.Handle)?.Current.Name);

            if (!read.Wait(AutomationBudget) || !read.IsCompletedSuccessfully)
            {
                return false;
            }

            return LooksPrivate(read.Result, window.Title);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo saber si la ventana era privada.");
            return false;
        }
    }

    /// <summary>
    /// La decisión, aparte de dónde salen los datos, para poder probarla.
    ///
    /// Lo que sobra del título es el sitio donde vive la marca. Si los dos nombres no se
    /// parecen —otro navegador, otra versión—, se mira la cola, que es donde también la
    /// ponen: «… (Incognito)», «… [InPrivate]», «… — Navegación privada».
    /// </summary>
    internal static bool LooksPrivate(string? automationName, string windowTitle)
    {
        if (string.IsNullOrEmpty(automationName))
        {
            return false;
        }

        var title = windowTitle ?? string.Empty;

        var extra = title.Length > 0 && automationName.StartsWith(title, StringComparison.Ordinal)
            ? automationName[title.Length..]
            : automationName[Math.Max(0, automationName.Length - 40)..];

        var tail = Simplify(extra);

        return PrivateMarkers.Any(marker => tail.Contains(marker, StringComparison.Ordinal));
    }

    /// <summary>
    /// Cómo llama cada navegador a lo mismo, ya sin acentos ni mayúsculas.
    ///
    /// Están los nombres en español y en inglés porque el navegador va en el idioma de quien
    /// lo usa, no en el de quien programa.
    /// </summary>
    private static readonly string[] PrivateMarkers =
        ["incognito", "inprivate", "privada", "privado", "private", "anonima", "anonimo"];

    /// <summary>Minúsculas y sin acentos, para poder comparar «incógnito» con «incognito».</summary>
    private static string Simplify(string text) => WindowText.Simplify(text);

    /// <summary>Dirección que muestra la barra del navegador, o <c>null</c> si no se pudo leer.</summary>
    public string? AddressBarOf(nint handle)
    {
        var search = Task.Run(() =>
        {
            var root = AutomationElement.FromHandle(handle);
            return root is null ? null : FindUrl(root, 0);
        });

        // Espera acotada: si el navegador no contesta a tiempo, se sigue sin la dirección.
        if (!search.Wait(AutomationBudget))
        {
            _logger.LogDebug("La barra de direcciones no respondió a tiempo.");
            return null;
        }

        return search.IsCompletedSuccessfully ? search.Result : null;
    }

    /// <summary>
    /// Recorre el árbol de automatización por niveles, en busca de un campo de edición cuyo
    /// contenido parezca una dirección.
    ///
    /// Se recorre a mano y con tope de profundidad en vez de usar una búsqueda de
    /// descendientes: esa recorrería también todo el contenido de la página, que en una web
    /// cargada son miles de elementos.
    /// </summary>
    private static string? FindUrl(AutomationElement element, int depth)
    {
        if (depth > MaxDepth)
        {
            return null;
        }

        var walker = TreeWalker.ControlViewWalker;

        for (var child = walker.GetFirstChild(element);
             child is not null;
             child = walker.GetNextSibling(child))
        {
            if (Equals(child.Current.ControlType, ControlType.Edit)
                && child.TryGetCurrentPattern(ValuePattern.Pattern, out var pattern)
                && pattern is ValuePattern value
                && LooksLikeAddress(value.Current.Value) is { } address)
            {
                return address;
            }

            // El contenido de la página no interesa y es lo más caro de recorrer.
            if (Equals(child.Current.ControlType, ControlType.Document))
            {
                continue;
            }

            if (FindUrl(child, depth + 1) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    /// <summary>
    /// Decide si lo que hay en el campo es una dirección y no una búsqueda a medio escribir.
    ///
    /// La barra del navegador acepta las dos cosas, y guardar «cómo hacer una consulta sql»
    /// como si fuera una página dejaría un vínculo que no lleva a ninguna parte.
    /// </summary>
    private static string? LooksLikeAddress(string? text)
    {
        var candidate = text?.Trim();

        if (string.IsNullOrEmpty(candidate) || candidate.Contains(' '))
        {
            return null;
        }

        if (Uri.TryCreate(candidate, UriKind.Absolute, out var absolute)
            && absolute.Scheme is "http" or "https")
        {
            return candidate;
        }

        // La barra suele esconder el «https://». Sin esquema se exige que al menos tenga
        // forma de servidor: algo, un punto y algo más.
        var host = candidate.Split('/')[0];

        return host.Contains('.') && host.Length > 3 && !host.StartsWith('.') && !host.EndsWith('.')
            ? "https://" + candidate
            : null;
    }
}
