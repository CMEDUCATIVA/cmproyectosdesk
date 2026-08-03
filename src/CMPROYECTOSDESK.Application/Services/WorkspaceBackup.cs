using System.Text.Json;
using System.Text.Json.Serialization;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Una copia del panel entero: los ajustes y el árbol con todo lo vinculado.
///
/// Es un archivo de texto legible a propósito. Quien lo abra tiene que poder ver qué guardó
/// —sus carpetas, sus páginas, sus grupos de pestañas— y no un bloque binario opaco. También
/// permite editarlo a mano si algo se tuerce, y compararlo entre dos copias.
///
/// Lo que **no** lleva: contraseñas. La del servidor vive cifrada con la cuenta de Windows y
/// no se puede llevar de un equipo a otro; sacarla aquí sería regalarla.
/// </summary>
public sealed class WorkspaceBackup
{
    /// <summary>
    /// Versión del formato. Si algún día cambia la forma del archivo, es lo que permitirá
    /// leer los antiguos en vez de rechazarlos.
    /// </summary>
    public int Version { get; set; } = 1;

    public DateTimeOffset ExportedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>Nombre del equipo del que salió, para orientarse entre varias copias.</summary>
    public string Machine { get; set; } = string.Empty;

    public ApplicationSettings? Settings { get; set; }

    public List<WorkspaceNode> Nodes { get; set; } = [];

    private static readonly JsonSerializerOptions Format = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() },
    };

    public string ToJson() => JsonSerializer.Serialize(this, Format);

    /// <summary>
    /// Lee una copia. Devuelve <c>null</c> si el archivo no es una copia de CMPROYECTOSDESK o está
    /// roto: es preferible decir «esto no vale» a importar medio panel.
    /// </summary>
    public static WorkspaceBackup? FromJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var backup = JsonSerializer.Deserialize<WorkspaceBackup>(json, Format);

            // Se exige que traiga nodos, y no solo que sea un JSON válido: cualquier archivo
            // con llaves se deja leer y llenaría los campos con sus valores por defecto. Una
            // copia de verdad siempre trae al menos la barra del entorno común.
            return backup is { Version: > 0, Nodes.Count: > 0 } ? backup : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Arma la copia a partir de lo que hay ahora mismo en el panel.</summary>
    public static WorkspaceBackup From(
        IEnumerable<WorkspaceNode> nodes, ApplicationSettings settings, string machine)
    {
        ArgumentNullException.ThrowIfNull(nodes);
        ArgumentNullException.ThrowIfNull(settings);

        return new WorkspaceBackup
        {
            Machine = machine,
            Settings = settings,
            Nodes = [.. nodes],
        };
    }
}
