using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Persistence;

/// <summary>
/// Implementación SQLite de <see cref="ITreeRepository"/>.
///
/// Todo se escribe con parámetros —nunca por concatenación— y las operaciones que tocan
/// más de una fila van en transacción. Las fechas se guardan en ISO 8601 con desfase
/// horario para que la base sea legible y no dependa de la zona del equipo.
/// </summary>
/// <remarks>
/// La parte que trata con la tabla de recursos vive en el archivo hermano
/// <c>SqliteTreeRepository.Resources.cs</c>: son dos asuntos distintos y juntos pasaban de
/// las cuatrocientas líneas.
/// </remarks>
public sealed partial class SqliteTreeRepository : ITreeRepository
{
    private readonly CMPROYECTOSDESKDatabase _database;
    private readonly ILogger<SqliteTreeRepository> _logger;

    public SqliteTreeRepository(CMPROYECTOSDESKDatabase database, ILogger<SqliteTreeRepository> logger)
    {
        _database = database;
        _logger = logger;
    }

    public async Task<IReadOnlyList<WorkspaceNode>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();

        // Una sola consulta con LEFT JOIN: el recurso es opcional y traerlo aparte
        // obligaría a una segunda pasada por cada nodo.
        command.CommandText = """
            SELECT  n.Id, n.ParentId, n.NodeType, n.CustomName, n.OriginalName, n.Icon,
                    n.Color, n.SortOrder, n.IsExpanded, n.CreatedAt, n.UpdatedAt, n.NodeRole,
                    r.Id, r.ResourceType, r.Path, r.Url, r.ExecutablePath, r.Arguments,
                    r.WorkingDirectory, r.PreferredApplication, r.BrowserProfile,
                    r.OpenBehavior, r.CloseBehavior, r.LastKnownWindowHandle,
                    r.LastKnownProcessId, r.LastKnownProcessName, r.LastKnownWindowTitle,
                    r.LastOpenedAt, r.LastClosedAt, r.OpenInAppMode, r.OpenInPrivateWindow,
                    r.TabUrls, r.LastCommandLine, r.LastWorkingDirectory
            FROM    Nodes n
            LEFT JOIN Resources r ON r.NodeId = n.Id
            ORDER BY n.ParentId, n.SortOrder
            """;

        var nodes = new List<WorkspaceNode>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);

        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var node = new WorkspaceNode
            {
                Id = ReadGuid(reader, 0),
                ParentId = reader.IsDBNull(1) ? null : ReadGuid(reader, 1),
                NodeType = (NodeType)reader.GetInt32(2),
                CustomName = reader.GetString(3),
                OriginalName = reader.IsDBNull(4) ? null : reader.GetString(4),
                Icon = reader.IsDBNull(5) ? null : reader.GetString(5),
                Color = reader.IsDBNull(6) ? null : reader.GetString(6),
                SortOrder = reader.GetInt32(7),
                IsExpanded = reader.GetInt32(8) != 0,
                CreatedAt = ReadDate(reader, 9),
                UpdatedAt = ReadDate(reader, 10),
                Role = (NodeRole)reader.GetInt32(11),
            };

            // Los índices del recurso empiezan en 12 porque IsProtected ocupa el 11. De ahí
            // en adelante los lee ReadResource, en el archivo hermano, junto a la escritura:
            // así una columna nueva se añade en un solo sitio.
            if (!reader.IsDBNull(12))
            {
                node.Resource = ReadResource(reader, node.Id);
            }

            nodes.Add(node);
        }

        return nodes;
    }

    public async Task AddAsync(WorkspaceNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await InsertNodeAsync(connection, transaction, node, cancellationToken).ConfigureAwait(false);

        if (node.Resource is not null)
        {
            node.Resource.NodeId = node.Id;
            await InsertResourceAsync(connection, transaction, node.Resource, cancellationToken)
                .ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Nodo {Id} «{Name}» creado.", node.Id, node.CustomName);
    }

    public async Task UpdateAsync(WorkspaceNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        node.UpdatedAt = DateTimeOffset.Now;

        await using var connection = _database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using (var command = connection.CreateCommand())
        {
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE Nodes
                SET    ParentId = $parentId, NodeType = $nodeType, CustomName = $customName,
                       OriginalName = $originalName, Icon = $icon, Color = $color,
                       SortOrder = $sortOrder, IsExpanded = $isExpanded, UpdatedAt = $updatedAt
                WHERE  Id = $id
                """;

            command.Parameters.AddWithValue("$id", node.Id.ToString());
            command.Parameters.AddWithValue("$parentId", (object?)node.ParentId?.ToString() ?? DBNull.Value);
            command.Parameters.AddWithValue("$nodeType", (int)node.NodeType);
            command.Parameters.AddWithValue("$customName", node.CustomName);
            command.Parameters.AddWithValue("$originalName", (object?)node.OriginalName ?? DBNull.Value);
            command.Parameters.AddWithValue("$icon", (object?)node.Icon ?? DBNull.Value);
            command.Parameters.AddWithValue("$color", (object?)node.Color ?? DBNull.Value);
            command.Parameters.AddWithValue("$sortOrder", node.SortOrder);
            command.Parameters.AddWithValue("$isExpanded", node.IsExpanded ? 1 : 0);
            command.Parameters.AddWithValue("$updatedAt", Format(node.UpdatedAt));

            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        if (node.Resource is not null)
        {
            node.Resource.NodeId = node.Id;
            await UpsertResourceAsync(connection, transaction, node.Resource, cancellationToken)
                .ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task UpdateResourceAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        var rows = await UpdateResourceRowAsync(connection, transaction, resource, cancellationToken)
            .ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        if (rows == 0)
        {
            _logger.LogDebug(
                "No se guardó la memoria del recurso {Id}: su nodo ya no está en el panel.",
                resource.Id);
        }
    }

    public async Task DeleteAsync(Guid nodeId, CancellationToken cancellationToken = default)
    {
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();

        // El borrado en cascada de la descendencia lo hace la propia base gracias a la
        // clave foránea autorreferenciada, con PRAGMA foreign_keys activo en la conexión.
        command.CommandText = "DELETE FROM Nodes WHERE Id = $id";
        command.Parameters.AddWithValue("$id", nodeId.ToString());

        var affected = await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Nodo {Id} eliminado ({Affected} filas).", nodeId, affected);
    }

    public async Task ApplyMovesAsync(
        IReadOnlyCollection<NodePlacement> placements,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(placements);

        if (placements.Count == 0)
        {
            return;
        }

        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var transaction = (SqliteTransaction)await connection
            .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            UPDATE Nodes
            SET    ParentId = $parentId, SortOrder = $sortOrder, UpdatedAt = $updatedAt
            WHERE  Id = $id
            """;

        // Los parámetros se declaran una vez y se reutilizan: mover una rama grande puede
        // suponer decenas de filas y no tiene sentido reconstruir el comando en cada una.
        var idParam = command.Parameters.Add("$id", SqliteType.Text);
        var parentParam = command.Parameters.Add("$parentId", SqliteType.Text);
        var orderParam = command.Parameters.Add("$sortOrder", SqliteType.Integer);
        var updatedParam = command.Parameters.Add("$updatedAt", SqliteType.Text);
        updatedParam.Value = Format(DateTimeOffset.Now);

        foreach (var placement in placements)
        {
            idParam.Value = placement.Id.ToString();
            parentParam.Value = (object?)placement.ParentId?.ToString() ?? DBNull.Value;
            orderParam.Value = placement.SortOrder;
            await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
        }

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        _logger.LogDebug("Reubicados {Count} nodos.", placements.Count);
    }

    public async Task SetExpandedAsync(
        Guid nodeId, bool isExpanded, CancellationToken cancellationToken = default)
    {
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();

        // Expandir no cambia el contenido del nodo, así que no se toca UpdatedAt: esa marca
        // sirve para saber cuándo cambió el recurso de verdad.
        command.CommandText = "UPDATE Nodes SET IsExpanded = $isExpanded WHERE Id = $id";
        command.Parameters.AddWithValue("$id", nodeId.ToString());
        command.Parameters.AddWithValue("$isExpanded", isExpanded ? 1 : 0);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task RenameAsync(
        Guid nodeId, string customName, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(customName);
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();

        command.CommandText = "UPDATE Nodes SET CustomName = $name, UpdatedAt = $updatedAt WHERE Id = $id";
        command.Parameters.AddWithValue("$id", nodeId.ToString());
        command.Parameters.AddWithValue("$name", customName);
        command.Parameters.AddWithValue("$updatedAt", Format(DateTimeOffset.Now));

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------ Auxiliares

    private static async Task InsertNodeAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        WorkspaceNode node,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            INSERT INTO Nodes (Id, ParentId, NodeType, CustomName, OriginalName, Icon, Color,
                               SortOrder, IsExpanded, CreatedAt, UpdatedAt, IsProtected, NodeRole)
            VALUES ($id, $parentId, $nodeType, $customName, $originalName, $icon, $color,
                    $sortOrder, $isExpanded, $createdAt, $updatedAt, $isProtected, $nodeRole)
            """;

        command.Parameters.AddWithValue("$id", node.Id.ToString());
        command.Parameters.AddWithValue("$parentId", (object?)node.ParentId?.ToString() ?? DBNull.Value);
        command.Parameters.AddWithValue("$nodeType", (int)node.NodeType);
        command.Parameters.AddWithValue("$customName", node.CustomName);
        command.Parameters.AddWithValue("$originalName", (object?)node.OriginalName ?? DBNull.Value);
        command.Parameters.AddWithValue("$icon", (object?)node.Icon ?? DBNull.Value);
        command.Parameters.AddWithValue("$color", (object?)node.Color ?? DBNull.Value);
        command.Parameters.AddWithValue("$sortOrder", node.SortOrder);
        command.Parameters.AddWithValue("$isExpanded", node.IsExpanded ? 1 : 0);
        command.Parameters.AddWithValue("$createdAt", Format(node.CreatedAt));
        command.Parameters.AddWithValue("$updatedAt", Format(node.UpdatedAt));
        // IsProtected se sigue escribiendo aunque ya se derive del papel: mantiene legible
        // la base para un binario de la versión anterior.
        command.Parameters.AddWithValue("$isProtected", node.IsProtected ? 1 : 0);
        command.Parameters.AddWithValue("$nodeRole", (int)node.Role);

        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }


    private static Guid ReadGuid(SqliteDataReader reader, int ordinal) =>
        Guid.Parse(reader.GetString(ordinal));

    private static DateTimeOffset ReadDate(SqliteDataReader reader, int ordinal) =>
        DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture);

    private static string Format(DateTimeOffset value) =>
        value.ToString("o", CultureInfo.InvariantCulture);

    private static string? FormatOrNull(DateTimeOffset? value) =>
        value is null ? null : Format(value.Value);
}
