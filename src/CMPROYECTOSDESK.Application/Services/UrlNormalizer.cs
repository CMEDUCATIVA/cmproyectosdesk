namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Normaliza y compara direcciones web (§13, §14).
///
/// Comparar URLs con exactitud es imposible en general —la misma página puede servirse con
/// y sin «www», con parámetros de seguimiento distintos o con un ancla al final—, así que
/// aquí se aplica un criterio explícito y conservador: mismo esquema, mismo host sin
/// «www», misma ruta y mismos parámetros significativos. El ancla se ignora porque nunca
/// cambia el documento que el navegador tiene abierto.
/// </summary>
public static class UrlNormalizer
{
    /// <summary>Parámetros de seguimiento que no identifican contenido distinto.</summary>
    private static readonly HashSet<string> TrackingParameters = new(StringComparer.OrdinalIgnoreCase)
    {
        "utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content",
        "gclid", "fbclid", "msclkid", "mc_cid", "mc_eid",
    };

    /// <summary>
    /// Completa el esquema si falta y devuelve la dirección tal como se guardará. No se
    /// alteran los parámetros: lo que el usuario guardó es lo que se abrirá.
    /// </summary>
    public static string Normalize(string url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        var trimmed = url.Trim();

        // Sin esquema, el shell trataría «ejemplo.com» como un archivo inexistente.
        if (!trimmed.Contains("://", StringComparison.Ordinal)
            && !trimmed.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = "https://" + trimmed;
        }

        return trimmed;
    }

    /// <summary>Forma canónica usada solo para comparar, nunca para abrir.</summary>
    public static string ToComparisonKey(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
        {
            return string.Empty;
        }

        if (!Uri.TryCreate(Normalize(url), UriKind.Absolute, out var uri))
        {
            return url.Trim().ToLowerInvariant();
        }

        var host = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)
            ? uri.Host[4..]
            : uri.Host;

        var path = uri.AbsolutePath.TrimEnd('/');
        var query = FilterQuery(uri.Query);

        return $"{uri.Scheme.ToLowerInvariant()}://{host.ToLowerInvariant()}{path.ToLowerInvariant()}{query}";
    }

    /// <summary>Indica si dos direcciones apuntan, a efectos prácticos, a lo mismo.</summary>
    public static bool AreSame(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(ToComparisonKey(left), ToComparisonKey(right), StringComparison.Ordinal);
    }

    private static string FilterQuery(string query)
    {
        if (query.Length <= 1)
        {
            return string.Empty;
        }

        var kept = query[1..]
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Where(part => !TrackingParameters.Contains(part.Split('=', 2)[0]))
            .Select(part => part.ToLowerInvariant())
            .OrderBy(part => part, StringComparer.Ordinal)
            .ToList();

        return kept.Count == 0 ? string.Empty : "?" + string.Join('&', kept);
    }
}
