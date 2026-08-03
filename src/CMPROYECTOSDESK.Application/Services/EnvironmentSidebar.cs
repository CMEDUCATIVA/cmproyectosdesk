using System.Text.Json;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>Una entrada del menú lateral del proyecto: lo que se ve y a dónde lleva.</summary>
public sealed record EnvironmentModuleLink(string Name, string Url);

/// <summary>
/// Lectura del menú lateral de un proyecto de CMPROYECTOSBIM.
///
/// **Por qué se lee el menú y no se pregunta a la API.** La API v3 no publica qué módulos
/// tiene activos un proyecto: su representación de proyecto expone identificador, nombre,
/// estado y poco más. Además, esta instalación tiene módulos propios —IA colaborativa,
/// Gestor de Costos, Gestor PDF, WhatsApp, Contactos, Registro de Asistencia— que no
/// existen en OpenProject original, así que ninguna lista escrita de antemano podría
/// acertar. El menú lateral, en cambio, ya es exactamente lo que ese usuario ve en ese
/// proyecto: los módulos activos, con sus nombres y sus direcciones reales, y filtrado por
/// sus permisos.
///
/// El precio es depender del HTML. Se paga con cuidado: no se busca ninguna clase concreta
/// como ancla principal, se toma el bloque del menú y se queda con los enlaces del primer
/// nivel, sea cual sea la maquetación. Si un día no se encuentra nada, se dice y no se toca
/// el árbol; nunca se rellena con una lista inventada.
/// </summary>
public static class EnvironmentSidebar
{
    /// <summary>
    /// Guion que recoge el menú dentro de la página y lo devuelve por mensaje.
    ///
    /// Solo recoge; no decide nada. Filtrar y limpiar se hace en C#, donde se puede probar
    /// sin navegador. La profundidad de cada enlace —cuántas listas hay entre él y la raíz
    /// del menú— viaja con él para poder quedarse luego con el primer nivel.
    /// </summary>
    public const string ReadScript = """
        (function () {
          var raiz = document.querySelector('#main-menu')
                  || document.querySelector('nav#main-menu')
                  || document.querySelector('.main-menu')
                  || document.querySelector('#menu-sidebar');
          var elementos = [];
          if (raiz) {
            var enlaces = raiz.querySelectorAll('a[href]');
            for (var i = 0; i < enlaces.length; i++) {
              var a = enlaces[i];
              var profundidad = 0;
              for (var n = a.parentNode; n && n !== raiz; n = n.parentNode) {
                if (n.tagName === 'UL' || n.tagName === 'OL') { profundidad++; }
              }
              var titulo = a.querySelector(
                '.menu-item--title, .op-menu--item-title, .ActionListItem-label, .ellipsis');
              var texto = ((titulo ? titulo.textContent : a.textContent) || '')
                .replace(/\s+/g, ' ').trim();
              elementos.push({
                name: texto,
                href: a.getAttribute('href') || '',
                depth: profundidad
              });
            }
          }
          window.chrome.webview.postMessage(JSON.stringify({
            tag: 'sidebar',
            status: 200,
            body: JSON.stringify({ items: elementos })
          }));
        })();
        """;

    /// <summary>
    /// Convierte lo recogido en la lista de módulos.
    ///
    /// Se queda con los enlaces menos anidados —el primer nivel del menú, que es lo que se
    /// ve sin desplegar nada—, descarta lo que no lleva a un proyecto y quita repetidos
    /// conservando el orden del menú.
    /// </summary>
    public static IReadOnlyList<EnvironmentModuleLink> Read(string json, string baseUrl)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var origin = OriginOrNull(baseUrl);
        if (origin is null)
        {
            return [];
        }

        List<(string Name, string Href, int Depth)> raw;

        try
        {
            using var document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            raw = [];

            foreach (var item in items.EnumerateArray())
            {
                var name = Text(item, "name");
                var href = Text(item, "href");

                var depth = item.TryGetProperty("depth", out var d)
                            && d.ValueKind == JsonValueKind.Number
                            && d.TryGetInt32(out var value)
                    ? value
                    : 0;

                if (IsUsable(name, href))
                {
                    raw.Add((name, href, depth));
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        if (raw.Count == 0)
        {
            return [];
        }

        // El primer nivel es el menos anidado que haya llegado. No se supone que sea 1: en
        // unas versiones el menú envuelve los enlaces en una lista y en otras en dos.
        var top = raw.Min(r => r.Depth);

        var result = new List<EnvironmentModuleLink>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (name, href, depth) in raw.Where(r => r.Depth == top))
        {
            var url = Absolute(origin, href);

            if (seen.Add(url))
            {
                result.Add(new EnvironmentModuleLink(name, url));
            }
        }

        return result;
    }

    /// <summary>Dirección de la portada de un proyecto, que es de donde cuelga su menú.</summary>
    public static string ProjectUrl(string baseUrl, string project)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(baseUrl);
        ArgumentException.ThrowIfNullOrWhiteSpace(project);

        var root = UrlNormalizer.Normalize(baseUrl).TrimEnd('/');
        var identifier = project.Trim().Trim('/');

        return $"{root}/projects/{identifier}/";
    }

    private static bool IsUsable(string name, string href)
    {
        if (name.Length == 0 || href.Length == 0)
        {
            return false;
        }

        // Los desplegables, los botones de añadir y los anclas no llevan a ningún módulo.
        if (href.StartsWith('#')
            || href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase)
            || href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        // Todo módulo de proyecto vive bajo /projects/. Lo que no, es del menú general:
        // el buscador, la ayuda o la cuenta del usuario, que no pintan nada en esta rama.
        return href.Contains("/projects/", StringComparison.OrdinalIgnoreCase);
    }

    private static string Text(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? (value.GetString() ?? string.Empty).Trim()
            : string.Empty;

    private static string? OriginOrNull(string baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;

    private static string Absolute(string origin, string href)
    {
        if (Uri.TryCreate(href, UriKind.Absolute, out var absolute))
        {
            return absolute.ToString();
        }

        return href.StartsWith('/') ? origin + href : $"{origin}/{href}";
    }
}
