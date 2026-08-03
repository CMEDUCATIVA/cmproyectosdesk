namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Normaliza rutas para poder compararlas (§13).
///
/// Windows trata como la misma ruta cosas escritas de forma distinta: mayúsculas,
/// barras invertidas duplicadas, un «.» intercalado o una barra final. Sin normalizar,
/// CMPROYECTOSDESK abriría dos veces el mismo documento por haberlo añadido de dos maneras.
/// </summary>
public static class PathNormalizer
{
    /// <summary>
    /// Devuelve la ruta en forma canónica, conservando las mayúsculas originales para
    /// mostrarla: quien compara usa <see cref="AreSame"/>, que ya ignora el caso.
    /// </summary>
    public static string Normalize(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var trimmed = path.Trim().Trim('"');

        try
        {
            var full = System.IO.Path.GetFullPath(trimmed);

            // La barra final solo sobra si no estamos ante la raíz de una unidad: «C:\» sí
            // la necesita.
            if (full.Length > 3 && full.EndsWith(System.IO.Path.DirectorySeparatorChar))
            {
                full = full.TrimEnd(System.IO.Path.DirectorySeparatorChar);
            }

            return full;
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // Una ruta que el sistema no sabe interpretar se guarda tal cual: es preferible
            // conservar el dato del usuario y marcarla luego como no encontrada.
            return trimmed;
        }
    }

    /// <summary>Compara dos rutas ignorando mayúsculas y formas equivalentes.</summary>
    public static bool AreSame(string? left, string? right)
    {
        if (string.IsNullOrWhiteSpace(left) || string.IsNullOrWhiteSpace(right))
        {
            return false;
        }

        return string.Equals(Normalize(left), Normalize(right), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Indica si <paramref name="child"/> está dentro de <paramref name="parent"/>.</summary>
    public static bool IsInside(string parent, string child)
    {
        if (string.IsNullOrWhiteSpace(parent) || string.IsNullOrWhiteSpace(child))
        {
            return false;
        }

        var normalizedParent = Normalize(parent) + System.IO.Path.DirectorySeparatorChar;
        var normalizedChild = Normalize(child);

        return normalizedChild.StartsWith(normalizedParent, StringComparison.OrdinalIgnoreCase);
    }
}
