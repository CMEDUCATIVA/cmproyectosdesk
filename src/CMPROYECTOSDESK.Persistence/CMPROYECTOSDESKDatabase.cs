using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace CMPROYECTOSDESK.Persistence;

/// <summary>
/// Acceso a la base SQLite y aplicación de migraciones (§21).
///
/// El versionado se apoya en <c>PRAGMA user_version</c>, que SQLite guarda en la propia
/// cabecera del archivo: no hace falta una tabla de control ni un ORM. Cada archivo
/// <c>Migrations/NNN_*.sql</c> incrustado en el ensamblado se aplica una sola vez y en
/// orden, dentro de una transacción, de modo que una migración a medias nunca deja la
/// base en un estado intermedio.
/// </summary>
public sealed class CMPROYECTOSDESKDatabase
{
    private readonly string _connectionString;
    private readonly ILogger<CMPROYECTOSDESKDatabase> _logger;
    private readonly SemaphoreSlim _migrationGate = new(1, 1);
    private bool _migrated;

    public CMPROYECTOSDESKDatabase(string databasePath, ILogger<CMPROYECTOSDESKDatabase> logger)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databasePath);

        DatabasePath = databasePath;
        _logger = logger;

        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,

            // El panel lee y escribe desde el hilo de interfaz y desde tareas en segundo
            // plano; la caché compartida más WAL evitan bloqueos entre ambos.
            Cache = SqliteCacheMode.Shared,
            Pooling = true,
        }.ToString();
    }

    public string DatabasePath { get; }

    /// <summary>Abre una conexión ya configurada. Quien la pide, la cierra.</summary>
    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();

        using var pragma = connection.CreateCommand();

        // Las claves foráneas de SQLite están desactivadas por defecto en cada conexión;
        // sin esto, el borrado en cascada de una rama con hijos no ocurriría.
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
        pragma.ExecuteNonQuery();

        return connection;
    }

    /// <summary>Aplica las migraciones pendientes. Es idempotente y seguro entre hilos.</summary>
    public async Task MigrateAsync(CancellationToken cancellationToken = default)
    {
        if (_migrated)
        {
            return;
        }

        await _migrationGate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            if (_migrated)
            {
                return;
            }

            await using var connection = OpenConnection();

            // WAL permite leer mientras se escribe y sobrevive mucho mejor a un apagón
            // que el diario por retroceso. Es persistente: basta con fijarlo una vez.
            await ExecuteAsync(connection, "PRAGMA journal_mode = WAL;", cancellationToken)
                .ConfigureAwait(false);

            var current = await GetUserVersionAsync(connection, cancellationToken).ConfigureAwait(false);
            var migrations = LoadMigrations();

            foreach (var (version, name, sql) in migrations.Where(m => m.Version > current))
            {
                _logger.LogInformation("Aplicando migración {Version}: {Name}.", version, name);

                await using var transaction = await connection
                    .BeginTransactionAsync(cancellationToken).ConfigureAwait(false);

                try
                {
                    await using (var command = connection.CreateCommand())
                    {
                        command.Transaction = (SqliteTransaction)transaction;
                        command.CommandText = sql;
                        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    // user_version no admite parámetros: el valor viene de un entero
                    // extraído del nombre del archivo incrustado, no de datos externos.
                    await using (var command = connection.CreateCommand())
                    {
                        command.Transaction = (SqliteTransaction)transaction;
                        command.CommandText = $"PRAGMA user_version = {version};";
                        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    }

                    await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex)
                {
                    await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                    _logger.LogError(ex, "La migración {Version} falló y se ha revertido.", version);
                    throw;
                }
            }

            _migrated = true;
            _logger.LogInformation(
                "Base de datos lista en {Path} (versión {Version}).",
                DatabasePath,
                migrations.Count == 0 ? current : migrations[^1].Version);
        }
        finally
        {
            _migrationGate.Release();
        }
    }

    /// <summary>
    /// Lee los scripts incrustados y los ordena por el número del nombre. El número manda
    /// sobre el orden alfabético para que 010 vaya después de 009 y no entre 001 y 002.
    /// </summary>
    private static List<(int Version, string Name, string Sql)> LoadMigrations()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var results = new List<(int, string, string)>();

        foreach (var resource in assembly.GetManifestResourceNames()
                     .Where(n => n.Contains(".Migrations.", StringComparison.Ordinal)
                                 && n.EndsWith(".sql", StringComparison.OrdinalIgnoreCase)))
        {
            var fileName = resource[(resource.LastIndexOf(".Migrations.", StringComparison.Ordinal)
                                     + ".Migrations.".Length)..];

            var separator = fileName.IndexOf('_');
            if (separator <= 0 || !int.TryParse(fileName[..separator], out var version))
            {
                continue;
            }

            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            results.Add((version, fileName, reader.ReadToEnd()));
        }

        return results.OrderBy(r => r.Item1).ToList();
    }

    private static async Task<int> GetUserVersionAsync(
        SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";

        var result = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return result is null ? 0 : Convert.ToInt32(result);
    }

    private static async Task ExecuteAsync(
        SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }
}
