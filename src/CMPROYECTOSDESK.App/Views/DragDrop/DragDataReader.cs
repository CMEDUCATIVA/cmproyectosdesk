using System.IO;
using System.Text;
using System.Windows;

namespace CMPROYECTOSDESK.App.Views.DragDrop;

/// <summary>
/// Extrae rutas y direcciones de lo que se suelta sobre el panel (§6, §14).
///
/// Arrastrar una ventana entera no produce ningún evento: Windows no transporta ventanas,
/// transporta datos. Lo que sí llega, al arrastrar una pestaña del navegador o el icono de
/// su barra de direcciones, es la URL —y cada navegador la entrega en un formato distinto,
/// heredado de años de convenciones sin estandarizar. Aquí se prueban todos, del más
/// específico al más genérico.
/// </summary>
public static class DragDataReader
{
    /// <summary>Formato de Internet Explorer y Chromium, en Unicode.</summary>
    private const string UrlUnicodeFormat = "UniformResourceLocatorW";

    /// <summary>El mismo formato en ANSI, que algunas aplicaciones antiguas siguen usando.</summary>
    private const string UrlAnsiFormat = "UniformResourceLocator";

    /// <summary>Formato de Firefox: URL y título separados por un salto de línea.</summary>
    private const string MozillaUrlFormat = "text/x-moz-url";

    /// <summary>Archivos y carpetas soltados desde el Explorador.</summary>
    public static IReadOnlyList<string> ReadPaths(IDataObject? data)
    {
        if (data is null || !data.GetDataPresent(DataFormats.FileDrop))
        {
            return Array.Empty<string>();
        }

        return data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>();
    }

    /// <summary>
    /// Dirección web soltada, con su título si el origen lo incluye. Devuelve <c>null</c>
    /// si lo que llega no es una dirección http o https.
    /// </summary>
    public static (string Url, string? Title)? ReadUrl(IDataObject? data)
    {
        if (data is null)
        {
            return null;
        }

        // Firefox es el único que manda también el título de la pestaña, así que se prueba
        // primero: es el que da el mejor nombre inicial.
        if (TryReadStream(data, MozillaUrlFormat, Encoding.Unicode) is { } mozilla)
        {
            var parts = mozilla.Split('\n', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length > 0 && IsWebAddress(parts[0]))
            {
                return (parts[0].Trim(), parts.Length > 1 ? parts[1].Trim() : null);
            }
        }

        foreach (var (format, encoding) in new[]
                 {
                     (UrlUnicodeFormat, Encoding.Unicode),
                     (UrlAnsiFormat, Encoding.Default),
                 })
        {
            if (TryReadStream(data, format, encoding) is { } url && IsWebAddress(url))
            {
                return (url.Trim(), ReadTitleHint(data));
            }
        }

        // Último recurso: texto plano. Cubre arrastrar una dirección seleccionada desde
        // cualquier sitio, no solo desde un navegador.
        if (data.GetDataPresent(DataFormats.UnicodeText) || data.GetDataPresent(DataFormats.Text))
        {
            var text = (data.GetData(DataFormats.UnicodeText) ?? data.GetData(DataFormats.Text)) as string;

            if (IsWebAddress(text))
            {
                return (text!.Trim(), null);
            }
        }

        return null;
    }

    /// <summary>Hay algo aprovechable en lo que se está arrastrando.</summary>
    public static bool HasDroppableContent(IDataObject? data) =>
        ReadPaths(data).Count > 0 || ReadUrl(data) is not null;

    /// <summary>
    /// Los formatos de URL llegan como flujos con la cadena terminada en cero, no como
    /// texto: hay que leerlos a mano y cortar por el terminador.
    /// </summary>
    private static string? TryReadStream(IDataObject data, string format, Encoding encoding)
    {
        if (!data.GetDataPresent(format))
        {
            return null;
        }

        try
        {
            if (data.GetData(format) is not MemoryStream stream)
            {
                return data.GetData(format) as string;
            }

            var bytes = stream.ToArray();
            var text = encoding.GetString(bytes);

            var terminator = text.IndexOf('\0');
            return terminator >= 0 ? text[..terminator] : text;
        }
        catch
        {
            // Un formato mal formado no debe impedir que se prueben los demás.
            return null;
        }
    }

    /// <summary>
    /// Chromium acompaña la URL con el título de la pestaña en texto plano. No es fiable
    /// siempre, así que solo se usa si claramente no es otra dirección.
    /// </summary>
    private static string? ReadTitleHint(IDataObject data)
    {
        if (!data.GetDataPresent(DataFormats.UnicodeText))
        {
            return null;
        }

        var text = data.GetData(DataFormats.UnicodeText) as string;

        return string.IsNullOrWhiteSpace(text) || IsWebAddress(text) ? null : text.Trim();
    }

    private static bool IsWebAddress(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        return Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
               && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }
}
