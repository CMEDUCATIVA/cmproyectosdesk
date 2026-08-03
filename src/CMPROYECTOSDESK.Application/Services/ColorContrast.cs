using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Contraste entre colores (§3).
///
/// Hace falta porque el usuario puede pintar la cabecera del color que quiera, y el nombre
/// de la aplicación tiene que seguir leyéndose encima. En vez de fijar el blanco y el
/// naranja y confiar en que nadie elija un fondo claro, se calcula: si el color de marca no
/// contrasta lo suficiente con el fondo elegido, se aclara u oscurece hasta que lo haga,
/// conservando su tono.
///
/// La fórmula de luminancia relativa y la razón de contraste son las de las pautas de
/// accesibilidad WCAG, que es el criterio estándar y no una apreciación personal.
/// </summary>
public static class ColorContrast
{
    /// <summary>Razón mínima recomendada para texto grande. El título del panel lo es.</summary>
    public const double LargeTextRatio = 3.0;

    /// <summary>Razón mínima para texto normal.</summary>
    public const double NormalTextRatio = 4.5;

    /// <summary>Luminancia relativa, de 0 (negro) a 1 (blanco).</summary>
    public static double RelativeLuminance(Rgb color)
    {
        static double Channel(byte value)
        {
            var c = value / 255.0;

            // La corrección de gamma: el ojo no percibe el brillo de forma lineal.
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(color.R)) + (0.7152 * Channel(color.G)) + (0.0722 * Channel(color.B));
    }

    /// <summary>Razón de contraste entre dos colores, de 1 (idénticos) a 21 (negro y blanco).</summary>
    public static double Ratio(Rgb first, Rgb second)
    {
        var a = RelativeLuminance(first);
        var b = RelativeLuminance(second);

        var lighter = Math.Max(a, b);
        var darker = Math.Min(a, b);

        return (lighter + 0.05) / (darker + 0.05);
    }

    /// <summary>Blanco o negro, el que mejor se lea sobre el fondo indicado.</summary>
    public static Rgb BestTextColor(Rgb background) =>
        Ratio(Rgb.White, background) >= Ratio(Rgb.Black, background) ? Rgb.White : Rgb.Black;

    /// <summary>
    /// Ajusta el color hasta que contraste lo suficiente con el fondo, conservando su tono.
    ///
    /// Se mueve hacia el blanco o hacia el negro según qué lado tenga más recorrido, en
    /// pasos pequeños. Si ni el extremo lo consigue —un fondo gris medio deja poco margen—,
    /// se devuelve el que más contraste haya alcanzado: es preferible un naranja apagado
    /// pero legible que uno vivo e ilegible.
    /// </summary>
    public static Rgb EnsureContrast(Rgb color, Rgb background, double minimumRatio)
    {
        if (Ratio(color, background) >= minimumRatio)
        {
            return color;
        }

        // Sobre un fondo oscuro se aclara; sobre uno claro se oscurece.
        var towards = RelativeLuminance(background) < 0.5 ? Rgb.White : Rgb.Black;

        var best = color;
        var bestRatio = Ratio(color, background);

        for (var step = 1; step <= 20; step++)
        {
            var amount = step / 20.0;
            var candidate = Blend(color, towards, amount);
            var ratio = Ratio(candidate, background);

            if (ratio > bestRatio)
            {
                best = candidate;
                bestRatio = ratio;
            }

            if (ratio >= minimumRatio)
            {
                return candidate;
            }
        }

        return best;
    }

    /// <summary>Mezcla lineal entre dos colores. <paramref name="amount"/> va de 0 a 1.</summary>
    public static Rgb Blend(Rgb from, Rgb to, double amount)
    {
        var t = Math.Clamp(amount, 0, 1);

        static byte Mix(byte a, byte b, double t) => (byte)Math.Round(a + ((b - a) * t));

        return new Rgb(Mix(from.R, to.R, t), Mix(from.G, to.G, t), Mix(from.B, to.B, t));
    }
}
