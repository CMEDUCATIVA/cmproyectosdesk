namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Saca de un título de ventana el nombre del proyecto que hay abierto.
///
/// Los editores ponen en el título el archivo, el proyecto y su propio nombre, separados por
/// guiones: «app.py - ERP-DEEP - Visual Studio Code». El del medio es lo único que interesa,
/// porque es el nombre de la carpeta abierta y con él se puede encontrar la ruta completa.
///
/// Va aquí, en texto puro y sin tocar disco, para poder comprobarlo con títulos de verdad
/// sin depender de que haya un editor instalado.
/// </summary>
public static class EditorTitle
{
    /// <summary>Nombres con los que el editor se firma al final del título.</summary>
    private static readonly string[] Signatures =
    [
        "Visual Studio Code",
        "Visual Studio Code - Insiders",
        "VSCodium",
    ];

    /// <summary>
    /// Nombre de la carpeta abierta según el título, o <c>null</c> si el título no es de un
    /// editor conocido.
    ///
    /// Es un **candidato**, no una certeza. Con un archivo abierto el título trae dos trozos
    /// —«app.py - ERP-DEEP»— y el bueno es el segundo; con solo la carpeta trae uno
    /// —«ERP-DEEP»— y el bueno es ese; y en la pantalla de bienvenida trae uno que no es
    /// ninguna carpeta —«Welcome»—. Los tres casos se ven igual desde aquí, así que no se
    /// intenta adivinar: se devuelve el candidato y quien conoce las carpetas realmente
    /// abiertas es el que decide. Descartar por el título llevaba a perderse justo el caso
    /// más normal, el de tener un proyecto abierto sin ningún archivo delante.
    /// </summary>
    public static string? WorkspaceNameOf(string? title)
    {
        if (WorkspaceNameWithDetail(title) is not { } name)
        {
            return null;
        }

        // Los proyectos remotos llevan detrás dónde viven: «openproject [SSH: 192.168.1.62]».
        // El corchete no forma parte del nombre de la carpeta.
        var bracket = name.IndexOf(" [", StringComparison.Ordinal);

        return bracket > 0 ? name[..bracket].Trim() : name;
    }

    /// <summary>El último trozo del título, con su corchete si lo lleva.</summary>
    private static string? WorkspaceNameWithDetail(string? title)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var clean = title.Trim();

        // El círculo delante avisa de cambios sin guardar y no forma parte del nombre.
        clean = clean.TrimStart('●', '•', '*', ' ');

        // Cuando el editor va como administrador, Windows lo dice al final del título:
        // «… - Visual Studio Code [Administrator]». Sin quitar eso, la firma no coincide y no
        // se reconocía ninguna ventana elevada — que en este equipo son todas. Se quita solo
        // si lo que queda sí acaba en firma, para no comerse un corchete que forme parte del
        // nombre de verdad.
        if (clean.EndsWith(']') && !EndsWithSignature(clean))
        {
            var elevation = clean.LastIndexOf(" [", StringComparison.Ordinal);

            if (elevation > 0)
            {
                clean = clean[..elevation].TrimEnd();
            }
        }

        var signature = SignatureOf(clean);

        if (signature is null)
        {
            return null;
        }

        clean = clean[..^(signature.Length + 3)].Trim();

        var parts = clean.Split(" - ", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 0)
        {
            return null;
        }

        return parts[^1];
    }

    /// <summary>
    /// Lo que el título dice entre corchetes sobre dónde vive el proyecto: «SSH: 192.168.1.62»
    /// o el nombre del contenedor.
    ///
    /// Hace falta porque el nombre de la carpeta no siempre basta para saber cuál es. Dos
    /// contenedores distintos pueden tener los dos una carpeta «html», y sin esto se elegiría
    /// el primero que apareciera — o sea, la mitad de las veces el equivocado.
    /// </summary>
    public static string? DetailOf(string? title)
    {
        if (WorkspaceNameWithDetail(title) is not { } name)
        {
            return null;
        }

        var open = name.IndexOf(" [", StringComparison.Ordinal);

        return open > 0 && name.EndsWith(']')
            ? name[(open + 2)..^1].Trim()
            : null;
    }

    private static string? SignatureOf(string title) =>
        Signatures.FirstOrDefault(s => title.EndsWith(" - " + s, StringComparison.OrdinalIgnoreCase));

    private static bool EndsWithSignature(string title) => SignatureOf(title) is not null;
}
