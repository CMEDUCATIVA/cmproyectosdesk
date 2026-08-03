using System.Globalization;
using System.Text;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Búsqueda dentro del árbol (§18).
///
/// Dos decisiones marcan cómo se comporta:
///
/// • **Se ignoran los acentos.** En un panel con ramas como «IMPLEMENTACIÓN BIM» o
///   «REQUISITOS DE INFORMACIÓN», obligar a escribir las tildes convertiría el buscador en
///   un estorbo. Escribir «implementacion» encuentra «IMPLEMENTACIÓN».
///
/// • **Cada palabra se busca por separado y todas deben aparecer**, aunque sea en campos
///   distintos. Así «iso word» encuentra un documento de Word llamado «Norma ISO 19650»
///   sin tener que recordar el orden ni el nombre exacto.
/// </summary>
public static class NodeSearch
{
    /// <summary>Campos donde se busca, por orden de relevancia (§18).</summary>
    public static IEnumerable<string> FieldsOf(WorkspaceNode node)
    {
        ArgumentNullException.ThrowIfNull(node);

        yield return node.CustomName;

        if (node.OriginalName is { Length: > 0 } original)
        {
            yield return original;
        }

        if (node.Resource is not { } resource)
        {
            yield break;
        }

        if (resource.Path is { Length: > 0 } path)
        {
            yield return path;
        }

        if (resource.Url is { Length: > 0 } url)
        {
            yield return url;
        }

        if (resource.ExecutablePath is { Length: > 0 } executable)
        {
            yield return executable;
        }

        if (resource.PreferredApplication is { Length: > 0 } application)
        {
            yield return application;
        }
    }

    /// <summary>Indica si el nodo satisface la consulta.</summary>
    public static bool Matches(WorkspaceNode node, string query)
    {
        ArgumentNullException.ThrowIfNull(node);

        var terms = Tokenize(query);
        if (terms.Length == 0)
        {
            return false;
        }

        var haystack = string.Join('\n', FieldsOf(node).Select(Fold));

        return terms.All(term => haystack.Contains(term, StringComparison.Ordinal));
    }

    /// <summary>
    /// Nodos que coinciden, ordenados por utilidad: primero los que empiezan por lo escrito,
    /// después los que lo contienen en el nombre y por último los que solo coinciden en la
    /// ruta o la dirección.
    /// </summary>
    public static IReadOnlyList<WorkspaceNode> Search(TreeSnapshot tree, string query, int limit = 50)
    {
        ArgumentNullException.ThrowIfNull(tree);

        var terms = Tokenize(query);
        if (terms.Length == 0)
        {
            return Array.Empty<WorkspaceNode>();
        }

        return tree.All
            .Where(node => Matches(node, query))
            .OrderBy(node => Rank(node, terms))
            .ThenBy(node => node.CustomName, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .ToList();
    }

    /// <summary>Ruta jerárquica legible del nodo, del tipo «BIM › DIVINFRA › OIR» (§18).</summary>
    public static string BuildBreadcrumb(TreeSnapshot tree, WorkspaceNode node)
    {
        ArgumentNullException.ThrowIfNull(tree);
        ArgumentNullException.ThrowIfNull(node);

        var parts = tree.AncestorsOf(node.Id).Select(a => a.CustomName).Reverse().ToList();
        return parts.Count == 0 ? string.Empty : string.Join(" › ", parts);
    }

    private static int Rank(WorkspaceNode node, string[] terms)
    {
        var name = Fold(node.CustomName);

        if (terms.All(term => name.StartsWith(term, StringComparison.Ordinal)))
        {
            return 0;
        }

        if (terms.All(term => name.Contains(term, StringComparison.Ordinal)))
        {
            return 1;
        }

        return 2;
    }

    private static string[] Tokenize(string? query) =>
        string.IsNullOrWhiteSpace(query)
            ? Array.Empty<string>()
            : query.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(Fold)
                .Where(t => t.Length > 0)
                .ToArray();

    /// <summary>
    /// Reduce el texto a minúsculas sin acentos. La descomposición separa cada letra de su
    /// tilde en dos caracteres, y basta con descartar los segundos.
    /// </summary>
    private static string Fold(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var decomposed = value.ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(character);
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
