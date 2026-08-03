using System.Globalization;
using System.Text;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Texto de títulos y nombres de ventana, normalizado para poder compararlo.
/// </summary>
public static class WindowText
{
    /// <summary>Minúsculas y sin acentos, para poder comparar «incógnito» con «incognito».</summary>
    public static string Simplify(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var normalized = text.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(normalized.Length);

        foreach (var character in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString();
    }
}
