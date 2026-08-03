namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Separa una línea de órdenes en el programa y lo que va detrás.
///
/// Windows entrega la orden completa en una sola cadena —ejecutable incluido—, y para volver
/// a lanzarla hay que darle las dos partes por separado. La regla que aplica Windows para
/// saber dónde acaba el nombre del programa es la de las comillas: entre comillas, el nombre
/// llega hasta la comilla de cierre y puede contener espacios; sin ellas, acaba en el primer
/// espacio.
/// </summary>
public static class CommandLineText
{
    /// <summary>Lo que va después del programa, o cadena vacía si no va nada.</summary>
    public static string ArgumentsOf(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return string.Empty;
        }

        var line = commandLine.TrimStart();

        if (line.StartsWith('"'))
        {
            var closing = line.IndexOf('"', 1);

            // Comilla sin cerrar: la línea está mal formada y no hay forma honesta de
            // partirla, así que se devuelve vacío en vez de inventar un corte.
            return closing < 0 ? string.Empty : line[(closing + 1)..].Trim();
        }

        var space = line.IndexOf(' ');
        return space < 0 ? string.Empty : line[(space + 1)..].Trim();
    }

    /// <summary>El programa: la primera parte, ya sin comillas.</summary>
    public static string? ProgramOf(string? commandLine)
    {
        if (string.IsNullOrWhiteSpace(commandLine))
        {
            return null;
        }

        var line = commandLine.TrimStart();

        if (line.StartsWith('"'))
        {
            var closing = line.IndexOf('"', 1);
            return closing < 1 ? null : line[1..closing];
        }

        var space = line.IndexOf(' ');
        return space < 0 ? line : line[..space];
    }
}
