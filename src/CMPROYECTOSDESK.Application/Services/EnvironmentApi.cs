using System.Text.Json;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>Un proyecto del entorno, tal y como lo devuelve su API.</summary>
/// <param name="Identifier">
/// El que aparece en la dirección: en <c>…/projects/cmeducativa-1/…</c> es
/// <c>cmeducativa-1</c>. Es lo que hace falta para construir los enlaces de los módulos.
/// </param>
/// <param name="Name">Nombre legible, que es lo que el usuario reconoce en la lista.</param>
public sealed record EnvironmentProject(string Identifier, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// Lectura de las respuestas de la API v3 del entorno (OpenProject).
///
/// Aquí no se hace ninguna llamada de red: las peticiones las lanza el navegador
/// incrustado, que es quien tiene la sesión del usuario, y este código solo construye las
/// direcciones e interpreta el JSON que vuelve. Separarlo así permite probarlo sin
/// levantar ni un servidor ni una ventana.
///
/// Todas las lecturas son tolerantes: si el JSON no es el esperado se devuelve vacío en
/// vez de lanzar. Un cambio de formato en el servidor debe dejar al usuario sin lista de
/// proyectos, no tirar abajo la aplicación.
/// </summary>
public static class EnvironmentApi
{
    /// <summary>
    /// Proyectos por página. La API admite hasta 1000, pero paginar de cien en cien
    /// mantiene cada respuesta pequeña y la lista aparece antes en instalaciones grandes.
    /// </summary>
    public const int PageSize = 100;

    /// <summary>Quién es el usuario de la sesión actual.</summary>
    public const string CurrentUserPath = "/api/v3/users/me";

    /// <summary>
    /// Página de proyectos visibles para el usuario. En esta API <c>offset</c> es el
    /// número de página empezando en 1, no un desplazamiento en elementos.
    /// </summary>
    public static string ProjectsPath(int page) =>
        $"/api/v3/projects?pageSize={PageSize}&offset={Math.Max(1, page)}";

    /// <summary>
    /// Nombre del usuario de la sesión, o <c>null</c> si no hay sesión iniciada.
    ///
    /// No basta con que la respuesta sea correcta: un entorno que permita el acceso
    /// anónimo devuelve igualmente un usuario, pero sin identificador de acceso. Se exige
    /// <c>login</c> con contenido, que es lo que distingue a una persona que ha entrado
    /// de un visitante.
    /// </summary>
    public static string? ReadSignedInUser(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            if (!root.TryGetProperty("login", out var login)
                || login.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(login.GetString()))
            {
                return null;
            }

            var name = root.TryGetProperty("name", out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

            return string.IsNullOrWhiteSpace(name) ? login.GetString() : name;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Proyectos de una página de resultados. Se descartan los archivados: siguen
    /// existiendo en la API pero sus módulos ya no se pueden usar.
    /// </summary>
    public static IReadOnlyList<EnvironmentProject> ReadProjects(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("_embedded", out var embedded)
                || !embedded.TryGetProperty("elements", out var elements)
                || elements.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var projects = new List<EnvironmentProject>();

            foreach (var element in elements.EnumerateArray())
            {
                if (element.TryGetProperty("active", out var active)
                    && active.ValueKind == JsonValueKind.False)
                {
                    continue;
                }

                if (!element.TryGetProperty("identifier", out var identifier)
                    || identifier.ValueKind != JsonValueKind.String
                    || identifier.GetString() is not { Length: > 0 } id)
                {
                    continue;
                }

                var name = element.TryGetProperty("name", out var value)
                           && value.ValueKind == JsonValueKind.String
                           && value.GetString() is { Length: > 0 } text
                    ? text
                    : id;

                projects.Add(new EnvironmentProject(id, name));
            }

            return projects;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// Cuántos proyectos hay en total, según la propia respuesta. Sirve para saber si
    /// quedan páginas por pedir; si el dato falta se devuelve <c>0</c>, que se interpreta
    /// como «no hay más».
    /// </summary>
    public static int ReadTotal(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return 0;
        }

        try
        {
            using var document = JsonDocument.Parse(json);

            return document.RootElement.TryGetProperty("total", out var total)
                   && total.ValueKind == JsonValueKind.Number
                   && total.TryGetInt32(out var value)
                ? value
                : 0;
        }
        catch (JsonException)
        {
            return 0;
        }
    }

    /// <summary>
    /// Origen de una dirección: esquema y servidor, sin ruta. Se usa para comprobar que el
    /// navegador incrustado sigue dentro del entorno antes de preguntarle nada: si el
    /// inicio de sesión ha saltado a otro servidor, una petición relativa iría a parar allí.
    /// </summary>
    public static string? OriginOf(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https"
            ? uri.GetLeftPart(UriPartial.Authority)
            : null;

    /// <summary>Las dos direcciones son del mismo servidor.</summary>
    public static bool SameOrigin(string? a, string? b) =>
        a is not null && b is not null
        && OriginOf(a) is { } left && OriginOf(b) is { } right
        && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
}
