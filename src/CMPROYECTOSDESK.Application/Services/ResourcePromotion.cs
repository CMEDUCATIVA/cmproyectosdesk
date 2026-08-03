using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Convierte una ventana vinculada en un guardado.
///
/// Es la diferencia entre «esta ventana que tienes abierta» y «esto que tienes guardado en el
/// disco». Una ventana vinculada depende de que la ventana exista: en cuanto se cierra el
/// programa, la fila apunta a algo que ya no está y el vínculo se pierde. Un guardado no
/// depende de nada: apunta a una ruta real, y sigue valiendo mañana, después de reiniciar y
/// dentro de tres semanas.
///
/// Así que en cuanto se averigua qué había dentro de la ventana —el documento, la carpeta
/// del proyecto— la fila **deja de ser una ventana** y pasa a ser eso mismo, exactamente
/// igual que si el usuario lo hubiera añadido desde el disco. A partir de ahí no hay vínculo
/// que perder.
///
/// Aquí solo se decide. Comprobar si una ruta existe es cosa de quien llame, que para eso
/// vive donde hay disco; así esta decisión se puede probar entera sin tocar ningún archivo.
/// </summary>
public static class ResourcePromotion
{
    /// <summary>Programas cuya carpeta abierta es un proyecto de código y no una carpeta cualquiera.</summary>
    private static readonly string[] CodeEditors = ["code", "code - insiders", "vscodium"];

    /// <summary>
    /// En qué se convertiría este recurso, o <c>null</c> si todavía no hay nada que guardar.
    /// </summary>
    /// <param name="probe">Qué es una ruta: un archivo, una carpeta o nada.</param>
    public static PromotionPlan? Plan(WorkspaceResource resource, Func<string, PathKind> probe)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(probe);

        // Solo se convierten las ventanas vinculadas. Lo demás ya nació siendo un guardado.
        if (resource.ResourceType != ResourceType.OpenWindow)
        {
            return null;
        }

        if (resource.ExecutablePath is not { Length: > 0 } executable)
        {
            return null;
        }

        var arguments = CommandLineText.ArgumentsOf(resource.LastCommandLine);
        var habiaRutas = false;

        foreach (var candidate in PathsIn(arguments))
        {
            habiaRutas = true;

            switch (probe(candidate))
            {
                case PathKind.File:
                    return new PromotionPlan(
                        ResourceFactory.FromPath(candidate, isDirectory: false),
                        "archivo");

                case PathKind.Directory:
                    var project = IsCodeEditor(executable);

                    return new PromotionPlan(
                        ResourceFactory.FromPath(candidate, isDirectory: true, looksLikeCodeProject: project),
                        project ? "proyecto" : "carpeta");
            }
        }

        // Había una ruta y ahora mismo no está: puede ser un disco desconectado o una
        // carpeta de red que vuelva más tarde. No se convierte nada — apuntar a un archivo
        // que no está sería cambiar un vínculo perdido por otro. Se deja como está y en la
        // siguiente vuelta se mira otra vez.
        if (habiaRutas)
        {
            return null;
        }

        // Sin ninguna ruta —un proyecto remoto por SSH, un contenedor— todavía se puede
        // guardar la orden completa: el programa más lo que hay que decirle para volver a
        // abrir aquello. Sigue sin depender de ninguna ventana.
        if (arguments.Length > 0)
        {
            return new PromotionPlan(
                new WorkspaceResource
                {
                    ResourceType = ResourceType.Application,
                    Path = executable,
                    ExecutablePath = executable,
                    Arguments = arguments,
                    WorkingDirectory = resource.LastWorkingDirectory,
                },
                "programa");
        }

        // Un programa abierto sin nada dentro —el Bloc de notas en blanco, un reproductor—
        // no tiene guardado que valga todavía. Se deja como está: convertirlo en «abre el
        // programa» sería perder la pista del título, que es lo único que ahora mismo
        // distingue esta fila de otra del mismo programa.
        return null;
    }

    /// <summary>
    /// Aplica el plan sobre el recurso, conservando su identidad y lo que el usuario haya
    /// decidido a mano.
    /// </summary>
    public static void Apply(WorkspaceResource resource, PromotionPlan plan)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(plan);

        var programa = resource.ExecutablePath;

        resource.ResourceType = plan.Shape.ResourceType;
        resource.Path = plan.Shape.Path;
        resource.ExecutablePath = plan.Shape.ExecutablePath ?? programa;

        // El guardado se abre con **el programa que lo tenía abierto**, no con lo que Windows
        // tenga asociado.
        //
        // Sin esto, una carpeta de trabajo convertida acababa abriéndose en el Explorador y
        // un documento en cualquier otro programa: se conservaba la ruta y se perdía el
        // sentido. Lo que se vincula es «esto abierto con aquello», y las dos mitades tienen
        // que viajar juntas. Si el usuario ya había elegido programa, manda el suyo.
        if (string.IsNullOrWhiteSpace(resource.PreferredApplication)
            && !string.IsNullOrWhiteSpace(programa)
            && !string.Equals(programa, resource.Path, StringComparison.OrdinalIgnoreCase))
        {
            resource.PreferredApplication = programa;
        }

        // Lo que el usuario haya escrito manda sobre lo observado, aquí también.
        if (string.IsNullOrWhiteSpace(resource.Arguments))
        {
            resource.Arguments = plan.Shape.Arguments;
        }

        if (string.IsNullOrWhiteSpace(resource.WorkingDirectory))
        {
            resource.WorkingDirectory = plan.Shape.WorkingDirectory;
        }
    }

    /// <summary>
    /// Las rutas que hay dentro de una línea de argumentos, en el orden en que aparecen.
    ///
    /// Se saltan las opciones —lo que empieza por guion o por barra— porque no son rutas, y
    /// se quitan las comillas: una ruta con espacios viaja entrecomillada y con las comillas
    /// puestas no existiría ningún archivo con ese nombre.
    /// </summary>
    private static IEnumerable<string> PathsIn(string arguments)
    {
        foreach (var token in Split(arguments))
        {
            if (token.StartsWith('-') || token.StartsWith('/'))
            {
                continue;
            }

            // Una dirección no es una ruta: los proyectos remotos llegan así.
            if (token.Contains("://", StringComparison.Ordinal))
            {
                continue;
            }

            if (token.Length > 0)
            {
                yield return token;
            }
        }
    }

    /// <summary>Parte una línea respetando lo que va entre comillas.</summary>
    private static IEnumerable<string> Split(string line)
    {
        var current = new System.Text.StringBuilder();
        var quoted = false;

        foreach (var character in line)
        {
            switch (character)
            {
                case '"':
                    quoted = !quoted;
                    break;

                case ' ' when !quoted:
                    if (current.Length > 0)
                    {
                        yield return current.ToString();
                        current.Clear();
                    }

                    break;

                default:
                    current.Append(character);
                    break;
            }
        }

        if (current.Length > 0)
        {
            yield return current.ToString();
        }
    }

    private static bool IsCodeEditor(string executable)
    {
        var name = System.IO.Path.GetFileNameWithoutExtension(executable);

        return CodeEditors.Contains(name, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>Qué hay en una ruta.</summary>
public enum PathKind
{
    None,
    File,
    Directory,
}

/// <summary>
/// En qué se convierte una fila y cómo llamarlo al contárselo al usuario.
/// </summary>
/// <param name="Shape">El recurso que sería si se hubiera añadido desde el disco.</param>
/// <param name="Description">La palabra que lo nombra: archivo, carpeta, proyecto o programa.</param>
public sealed record PromotionPlan(WorkspaceResource Shape, string Description);
