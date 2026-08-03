namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Traduce las direcciones con las que los editores nombran una carpeta abierta.
///
/// Un proyecto local es <c>file:///d%3A/trabajo/ERP-DEEP</c> y uno remoto —por SSH o dentro
/// de un contenedor— es <c>vscode-remote://…</c>. Del primero se saca una ruta de Windows;
/// el segundo no tiene ruta local que valga y viaja entero.
///
/// Está aquí, sin tocar disco, para poder comprobarlo con direcciones de verdad.
/// </summary>
public static class WorkspaceUri
{
    private const string LocalPrefix = "file:///";

    /// <summary>
    /// Ruta de Windows de una dirección local, o <c>null</c> si la carpeta no es local.
    ///
    /// No se usa <see cref="Uri.LocalPath"/> a propósito: el editor escribe los dos puntos
    /// de la unidad en forma escapada —<c>file:///d%3A/…</c>—, y así .NET ya no reconoce que
    /// aquello es una unidad y devuelve «/d:/carpeta», con una barra de más y todas del
    /// revés. Eso no vale para lanzar nada.
    /// </summary>
    public static string? LocalPathOf(string? uri)
    {
        if (uri is null || !uri.StartsWith(LocalPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = Uri.UnescapeDataString(uri[LocalPrefix.Length..]).Replace('/', '\\');

        return path.TrimEnd('\\') is { Length: > 0 } clean ? clean : null;
    }

    /// <summary>Cómo se le pide al editor que vuelva a abrir esa carpeta.</summary>
    public static string LaunchArgumentOf(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);

        return LocalPathOf(uri) is { Length: > 0 } path
            ? $"\"{path}\""
            : $"--folder-uri \"{uri}\"";
    }

    /// <summary>
    /// Si esa dirección se corresponde con lo que el título dice entre corchetes.
    ///
    /// Sirve para elegir entre varias carpetas que se llaman igual: dos contenedores pueden
    /// tener los dos una carpeta «html», y el nombre por sí solo no distingue una de otra.
    /// El título sí lo dice —«[Container … (wordpress-pg440…) @ 192.168.1.60]»— y ese mismo
    /// identificador está dentro de la dirección, solo que escrito en hexadecimal porque el
    /// editor guarda ahí un trozo de datos codificado. Se busca en las dos formas.
    ///
    /// Devuelve **cuánto** se parecen, no un sí o un no: la longitud de la pista más larga
    /// que encaja. Con un sí o un no no bastaba —dos contenedores llamados
    /// «wordpress-pg440…» y «wordpress-pocw8…» encajan los dos en la palabra «wordpress»— y
    /// ganaba el primero de la lista, o sea la mitad de las veces el equivocado. Puntuando,
    /// gana el que coincide en lo más específico, que es el identificador entero.
    ///
    /// Sin detalle no hay nada que comprobar y todos empatan a cero.
    /// </summary>
    public static int Score(string uri, string? detail)
    {
        ArgumentNullException.ThrowIfNull(uri);

        if (string.IsNullOrWhiteSpace(detail))
        {
            return 0;
        }

        var tokens = detail.Split([' ', '(', ')', ',', ':', '@'], StringSplitOptions.RemoveEmptyEntries)
            .Where(t => t.Length >= 8);

        var best = 0;

        foreach (var token in tokens)
        {
            if (token.Length > best
                && (uri.Contains(token, StringComparison.OrdinalIgnoreCase)
                    || uri.Contains(Hex(token), StringComparison.OrdinalIgnoreCase)))
            {
                best = token.Length;
            }
        }

        return best;
    }

    /// <summary>El texto escrito byte a byte en hexadecimal, que es como viaja dentro de la dirección.</summary>
    private static string Hex(string text) =>
        string.Concat(System.Text.Encoding.UTF8.GetBytes(text).Select(b => b.ToString("x2")));

    /// <summary>
    /// Nombre de la carpeta, que es lo único que también aparece en el título de la ventana
    /// y por tanto lo único con lo que se pueden cruzar las dos fuentes.
    /// </summary>
    public static string? NameOf(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri))
        {
            return null;
        }

        var path = LocalPathOf(uri) ?? Uri.UnescapeDataString(uri).TrimEnd('/');

        var separator = path.LastIndexOfAny(['\\', '/']);

        return separator < 0 || separator == path.Length - 1
            ? null
            : path[(separator + 1)..];
    }
}
