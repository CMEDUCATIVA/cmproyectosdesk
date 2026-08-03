using Microsoft.Data.Sqlite;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Persistence;

/// <summary>
/// La mitad del repositorio que trata con la tabla de recursos.
///
/// Va aparte del resto porque son dos asuntos distintos: el nodo es la posición en el árbol
/// —quién es su padre, en qué orden va, cómo se llama— y el recurso es el destino —qué se
/// abre, con qué y lo que se ha aprendido de él—. Un recurso tiene el triple de columnas
/// que un nodo, y mezclarlos dejaba un archivo donde había que ir contando ordinales para
/// encontrar nada.
/// </summary>
public sealed partial class SqliteTreeRepository
{
    /// <summary>
    /// Reescribe lo aprendido de un recurso que ya existe. Si no existe, no hace nada.
    ///
    /// Es una actualización a secas y no la inserción con reemplazo que usa el resto, y la
    /// diferencia importa: el guardado automático escribe **después**, cuando el usuario
    /// puede haber quitado esa fila del panel entre medias. Con la inserción, la base
    /// rechazaba la escritura por apuntar a un nodo que ya no está, el error subía y el
    /// recurso se quedaba en la cola reintentándolo cada media hora para siempre. Aquí eso
    /// no puede pasar: si el nodo se fue, no hay nada que actualizar y se acabó.
    /// </summary>
    private static async Task<int> UpdateResourceRowAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        WorkspaceResource resource,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        // Se escribe también el tipo y los argumentos porque una fila puede **cambiar de
        // naturaleza**: una ventana vinculada que ya sabe qué documento tenía dentro deja de
        // ser una ventana y pasa a ser ese documento. Si eso no bajara a disco, al arrancar
        // volvería a ser una ventana y se habría perdido justo lo que se quería conservar.
        command.CommandText = """
            UPDATE Resources
            SET    ResourceType = $resourceType,
                   Path = $path,
                   ExecutablePath = $exe,
                   Arguments = $args,
                   WorkingDirectory = $workDir,
                   PreferredApplication = $preferredApp,
                   LastKnownWindowHandle = $handle,
                   LastKnownProcessId = $pid,
                   LastKnownProcessName = $processName,
                   LastKnownWindowTitle = $windowTitle,
                   LastOpenedAt = $openedAt,
                   LastClosedAt = $closedAt,
                   LastCommandLine = $lastCommandLine,
                   LastWorkingDirectory = $lastWorkDir
            WHERE  NodeId = $nodeId
            """;

        command.Parameters.AddWithValue("$nodeId", resource.NodeId.ToString());
        command.Parameters.AddWithValue("$resourceType", (int)resource.ResourceType);
        command.Parameters.AddWithValue("$args", (object?)resource.Arguments ?? DBNull.Value);
        command.Parameters.AddWithValue("$workDir", (object?)resource.WorkingDirectory ?? DBNull.Value);
        command.Parameters.AddWithValue(
            "$preferredApp", (object?)resource.PreferredApplication ?? DBNull.Value);
        command.Parameters.AddWithValue("$handle", (object?)resource.LastKnownWindowHandle ?? DBNull.Value);
        command.Parameters.AddWithValue("$pid", (object?)resource.LastKnownProcessId ?? DBNull.Value);
        command.Parameters.AddWithValue("$processName", (object?)resource.LastKnownProcessName ?? DBNull.Value);
        command.Parameters.AddWithValue("$windowTitle", (object?)resource.LastKnownWindowTitle ?? DBNull.Value);
        command.Parameters.AddWithValue("$openedAt", (object?)FormatOrNull(resource.LastOpenedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$closedAt", (object?)FormatOrNull(resource.LastClosedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$lastCommandLine", (object?)resource.LastCommandLine ?? DBNull.Value);
        command.Parameters.AddWithValue("$lastWorkDir", (object?)resource.LastWorkingDirectory ?? DBNull.Value);
        command.Parameters.AddWithValue("$path", (object?)resource.Path ?? DBNull.Value);
        command.Parameters.AddWithValue("$exe", (object?)resource.ExecutablePath ?? DBNull.Value);

        return await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static Task InsertResourceAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        WorkspaceResource resource,
        CancellationToken cancellationToken) =>
        UpsertResourceAsync(connection, transaction, resource, cancellationToken);

    private static async Task UpsertResourceAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        WorkspaceResource resource,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;

        // ON CONFLICT sobre NodeId: cada nodo tiene como mucho un recurso, así que guardar
        // dos veces el mismo nodo actualiza en vez de duplicar. Es lo que sostiene el
        // guardado automático: por muchas veces que se guarde, la ficha sigue siendo una.
        command.CommandText = """
            INSERT INTO Resources (Id, NodeId, ResourceType, Path, Url, ExecutablePath, Arguments,
                                   WorkingDirectory, PreferredApplication, BrowserProfile,
                                   OpenBehavior, CloseBehavior, LastKnownWindowHandle,
                                   LastKnownProcessId, LastKnownProcessName, LastKnownWindowTitle,
                                   LastOpenedAt, LastClosedAt, OpenInAppMode, OpenInPrivateWindow,
                                   TabUrls, LastCommandLine, LastWorkingDirectory)
            VALUES ($id, $nodeId, $resourceType, $path, $url, $exe, $args, $workDir, $preferredApp,
                    $profile, $openBehavior, $closeBehavior, $handle, $pid, $processName,
                    $windowTitle, $openedAt, $closedAt, $appMode, $privateMode, $tabUrls,
                    $lastCommandLine, $lastWorkDir)
            ON CONFLICT(NodeId) DO UPDATE SET
                ResourceType = excluded.ResourceType,
                Path = excluded.Path,
                Url = excluded.Url,
                ExecutablePath = excluded.ExecutablePath,
                Arguments = excluded.Arguments,
                WorkingDirectory = excluded.WorkingDirectory,
                PreferredApplication = excluded.PreferredApplication,
                BrowserProfile = excluded.BrowserProfile,
                OpenBehavior = excluded.OpenBehavior,
                CloseBehavior = excluded.CloseBehavior,
                LastKnownWindowHandle = excluded.LastKnownWindowHandle,
                LastKnownProcessId = excluded.LastKnownProcessId,
                LastKnownProcessName = excluded.LastKnownProcessName,
                LastKnownWindowTitle = excluded.LastKnownWindowTitle,
                LastOpenedAt = excluded.LastOpenedAt,
                LastClosedAt = excluded.LastClosedAt,
                OpenInAppMode = excluded.OpenInAppMode,
                OpenInPrivateWindow = excluded.OpenInPrivateWindow,
                TabUrls = excluded.TabUrls,
                LastCommandLine = excluded.LastCommandLine,
                LastWorkingDirectory = excluded.LastWorkingDirectory
            """;

        command.Parameters.AddWithValue("$id", resource.Id.ToString());
        command.Parameters.AddWithValue("$nodeId", resource.NodeId.ToString());
        command.Parameters.AddWithValue("$resourceType", (int)resource.ResourceType);
        command.Parameters.AddWithValue("$path", (object?)resource.Path ?? DBNull.Value);
        command.Parameters.AddWithValue("$url", (object?)resource.Url ?? DBNull.Value);
        command.Parameters.AddWithValue("$exe", (object?)resource.ExecutablePath ?? DBNull.Value);
        command.Parameters.AddWithValue("$args", (object?)resource.Arguments ?? DBNull.Value);
        command.Parameters.AddWithValue("$workDir", (object?)resource.WorkingDirectory ?? DBNull.Value);
        command.Parameters.AddWithValue("$preferredApp", (object?)resource.PreferredApplication ?? DBNull.Value);
        command.Parameters.AddWithValue("$profile", (object?)resource.BrowserProfile ?? DBNull.Value);
        command.Parameters.AddWithValue("$openBehavior", (int)resource.OpenBehavior);
        command.Parameters.AddWithValue("$closeBehavior", (int)resource.CloseBehavior);
        command.Parameters.AddWithValue("$handle", (object?)resource.LastKnownWindowHandle ?? DBNull.Value);
        command.Parameters.AddWithValue("$pid", (object?)resource.LastKnownProcessId ?? DBNull.Value);
        command.Parameters.AddWithValue("$processName", (object?)resource.LastKnownProcessName ?? DBNull.Value);
        command.Parameters.AddWithValue("$windowTitle", (object?)resource.LastKnownWindowTitle ?? DBNull.Value);
        command.Parameters.AddWithValue("$openedAt", (object?)FormatOrNull(resource.LastOpenedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$closedAt", (object?)FormatOrNull(resource.LastClosedAt) ?? DBNull.Value);
        command.Parameters.AddWithValue("$appMode", resource.OpenInAppMode ? 1 : 0);
        command.Parameters.AddWithValue("$privateMode", resource.OpenInPrivateWindow ? 1 : 0);
        command.Parameters.AddWithValue(
            "$tabUrls",
            resource.TabUrls.Count == 0
                ? DBNull.Value
                : string.Join('\n', resource.TabUrls));
        command.Parameters.AddWithValue(
            "$lastCommandLine", (object?)resource.LastCommandLine ?? DBNull.Value);
        command.Parameters.AddWithValue(
            "$lastWorkDir", (object?)resource.LastWorkingDirectory ?? DBNull.Value);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Lee el recurso de la fila, si lo hay. Los ordinales empiezan donde acaban los del
    /// nodo, y por eso van los dos —consulta y lectura— en el mismo sitio: separarlos es
    /// pedir que un día alguien añada una columna en medio y desplace todo lo de abajo.
    /// </summary>
    private static WorkspaceResource ReadResource(SqliteDataReader reader, Guid nodeId) => new()
    {
        Id = ReadGuid(reader, 12),
        NodeId = nodeId,
        ResourceType = (ResourceType)reader.GetInt32(13),
        Path = reader.IsDBNull(14) ? null : reader.GetString(14),
        Url = reader.IsDBNull(15) ? null : reader.GetString(15),
        ExecutablePath = reader.IsDBNull(16) ? null : reader.GetString(16),
        Arguments = reader.IsDBNull(17) ? null : reader.GetString(17),
        WorkingDirectory = reader.IsDBNull(18) ? null : reader.GetString(18),
        PreferredApplication = reader.IsDBNull(19) ? null : reader.GetString(19),
        BrowserProfile = reader.IsDBNull(20) ? null : reader.GetString(20),
        OpenBehavior = (OpenBehavior)reader.GetInt32(21),
        CloseBehavior = (CloseBehavior)reader.GetInt32(22),
        LastKnownWindowHandle = reader.IsDBNull(23) ? null : reader.GetInt64(23),
        LastKnownProcessId = reader.IsDBNull(24) ? null : reader.GetInt32(24),
        LastKnownProcessName = reader.IsDBNull(25) ? null : reader.GetString(25),
        LastKnownWindowTitle = reader.IsDBNull(26) ? null : reader.GetString(26),
        LastOpenedAt = reader.IsDBNull(27) ? null : ReadDate(reader, 27),
        LastClosedAt = reader.IsDBNull(28) ? null : ReadDate(reader, 28),
        OpenInAppMode = !reader.IsDBNull(29) && reader.GetInt32(29) != 0,
        OpenInPrivateWindow = !reader.IsDBNull(30) && reader.GetInt32(30) != 0,
        TabUrls = ReadTabUrls(reader, 31),
        LastCommandLine = reader.IsDBNull(32) ? null : reader.GetString(32),
        LastWorkingDirectory = reader.IsDBNull(33) ? null : reader.GetString(33),
    };

    /// <summary>
    /// Direcciones de un grupo de pestañas. Van en una sola celda separadas por saltos de
    /// línea, que es un separador seguro: una URL no puede llevar uno dentro.
    /// </summary>
    private static List<string> ReadTabUrls(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? []
            : [.. reader.GetString(ordinal)
                .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
}
