using System.Globalization;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Persistence;

/// <summary>
/// Ajustes respaldados por la tabla <c>Settings</c> (§21).
///
/// Se guardan como pares clave/valor y no como un bloque serializado: así, añadir una
/// opción nueva no obliga a migrar nada, y un ajuste que falte o esté corrupto se resuelve
/// con su valor por defecto en vez de tirar abajo toda la configuración.
/// </summary>
public sealed class SqliteSettingsService : ISettingsService
{
    private readonly CMPROYECTOSDESKDatabase _database;
    private readonly ILogger<SqliteSettingsService> _logger;

    public SqliteSettingsService(CMPROYECTOSDESKDatabase database, ILogger<SqliteSettingsService> logger)
    {
        _database = database;
        _logger = logger;
    }

    public ApplicationSettings Current { get; private set; } = new();

    public event EventHandler<ApplicationSettings>? SettingsChanged;

    public async Task LoadAsync(CancellationToken cancellationToken = default)
    {
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        await using (var connection = _database.OpenConnection())
        await using (var command = connection.CreateCommand())
        {
            command.CommandText = "SELECT Key, Value FROM Settings";

            await using var reader = await command.ExecuteReaderAsync(cancellationToken)
                .ConfigureAwait(false);

            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                values[reader.GetString(0)] = reader.GetString(1);
            }
        }

        var defaults = new ApplicationSettings();

        Current = new ApplicationSettings
        {
            Edge = ReadEnum(values, "panel.edge", defaults.Edge),
            MonitorDeviceName = values.TryGetValue("panel.monitor", out var monitor) && monitor.Length > 0
                ? monitor
                : null,
            PanelWidth = ReadDouble(values, "panel.width", defaults.PanelWidth),
            Mode = ReadEnum(values, "panel.mode", defaults.Mode),
            HotZoneWidth = ReadInt(values, "edge.hotZoneWidth", defaults.HotZoneWidth),
            ShowDelayMs = ReadInt(values, "edge.showDelayMs", defaults.ShowDelayMs),
            HideDelayMs = ReadInt(values, "edge.hideDelayMs", defaults.HideDelayMs),
            AnimationMs = ReadInt(values, "panel.animationMs", defaults.AnimationMs),
            EdgeActivationEnabled = ReadBool(values, "edge.enabled", defaults.EdgeActivationEnabled),
            Hotkey = values.TryGetValue("hotkey", out var hotkey) && hotkey.Length > 0
                ? hotkey
                : defaults.Hotkey,
            ShowLiveThumbnails = ReadBool(values, "preview.enabled", defaults.ShowLiveThumbnails),
            ThumbnailDelayMs = ReadInt(values, "preview.delayMs", defaults.ThumbnailDelayMs),
            EnvironmentUrl = ReadText(values, "environment.url", defaults.EnvironmentUrl),
            EnvironmentProject = values.GetValueOrDefault("environment.project", defaults.EnvironmentProject),
            UseCustomColors = ReadBool(values, "look.custom", defaults.UseCustomColors),
            HeaderColor = ReadText(values, "look.header", defaults.HeaderColor),
            BodyColor = ReadText(values, "look.body", defaults.BodyColor),
            TextColor = ReadText(values, "look.text", defaults.TextColor),
            AccentColorOverride = values.GetValueOrDefault("look.accent", defaults.AccentColorOverride),
            PanelOpacityPercent = ReadInt(values, "look.opacity", defaults.PanelOpacityPercent),
            StartWithWindows = ReadBool(values, "startup.withWindows", defaults.StartWithWindows),
            StartupPolicy = ReadEnum(values, "startup.policy", defaults.StartupPolicy),
            DefaultOpenBehavior = ReadEnum(values, "behavior.defaultOpen", defaults.DefaultOpenBehavior),
            AllowForceClose = ReadBool(values, "behavior.allowForceClose", defaults.AllowForceClose),
            GracefulCloseTimeoutSeconds = ReadInt(
                values, "behavior.gracefulCloseSeconds", defaults.GracefulCloseTimeoutSeconds),
            AutoSaveMinutes = ReadInt(values, "data.autoSaveMinutes", defaults.AutoSaveMinutes),
            ConvertLinksToSaved = ReadBool(values, "data.convertLinks", defaults.ConvertLinksToSaved),
            ConvertLinksAsked = ReadBool(values, "data.convertLinksAsked", defaults.ConvertLinksAsked),
        };

        _logger.LogInformation("Ajustes cargados ({Count} valores guardados).", values.Count);
    }

    public async Task SaveAsync(
        ApplicationSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _database.MigrateAsync(cancellationToken).ConfigureAwait(false);

        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["panel.edge"] = settings.Edge.ToString(),
            ["panel.monitor"] = settings.MonitorDeviceName ?? string.Empty,
            ["panel.width"] = settings.PanelWidth.ToString(CultureInfo.InvariantCulture),
            ["panel.mode"] = settings.Mode.ToString(),
            ["panel.animationMs"] = settings.AnimationMs.ToString(CultureInfo.InvariantCulture),
            ["edge.hotZoneWidth"] = settings.HotZoneWidth.ToString(CultureInfo.InvariantCulture),
            ["edge.showDelayMs"] = settings.ShowDelayMs.ToString(CultureInfo.InvariantCulture),
            ["edge.hideDelayMs"] = settings.HideDelayMs.ToString(CultureInfo.InvariantCulture),
            ["edge.enabled"] = settings.EdgeActivationEnabled ? "1" : "0",
            ["hotkey"] = settings.Hotkey,
            ["preview.enabled"] = settings.ShowLiveThumbnails ? "1" : "0",
            ["preview.delayMs"] = settings.ThumbnailDelayMs.ToString(CultureInfo.InvariantCulture),
            ["environment.url"] = settings.EnvironmentUrl,
            ["environment.project"] = settings.EnvironmentProject,
            ["look.custom"] = settings.UseCustomColors ? "1" : "0",
            ["look.header"] = settings.HeaderColor,
            ["look.body"] = settings.BodyColor,
            ["look.text"] = settings.TextColor,
            ["look.accent"] = settings.AccentColorOverride,
            ["look.opacity"] = settings.PanelOpacityPercent.ToString(CultureInfo.InvariantCulture),
            ["startup.withWindows"] = settings.StartWithWindows ? "1" : "0",
            ["startup.policy"] = settings.StartupPolicy.ToString(),
            ["behavior.defaultOpen"] = settings.DefaultOpenBehavior.ToString(),
            ["behavior.allowForceClose"] = settings.AllowForceClose ? "1" : "0",
            ["behavior.gracefulCloseSeconds"] =
                settings.GracefulCloseTimeoutSeconds.ToString(CultureInfo.InvariantCulture),
            ["data.autoSaveMinutes"] = settings.AutoSaveMinutes.ToString(CultureInfo.InvariantCulture),
            ["data.convertLinks"] = settings.ConvertLinksToSaved ? "1" : "0",
            ["data.convertLinksAsked"] = settings.ConvertLinksAsked ? "1" : "0",
        };

        await using (var connection = _database.OpenConnection())
        await using (var transaction = (SqliteTransaction)await connection
                         .BeginTransactionAsync(cancellationToken).ConfigureAwait(false))
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO Settings (Key, Value) VALUES ($key, $value)
                ON CONFLICT(Key) DO UPDATE SET Value = excluded.Value
                """;

            var keyParam = command.Parameters.Add("$key", SqliteType.Text);
            var valueParam = command.Parameters.Add("$value", SqliteType.Text);

            foreach (var (key, value) in values)
            {
                keyParam.Value = key;
                valueParam.Value = value;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }

        Current = settings;
        SettingsChanged?.Invoke(this, settings);
        _logger.LogInformation("Ajustes guardados.");
    }

    // Todas las lecturas caen al valor por defecto si el dato falta o no se puede
    // interpretar: un ajuste corrupto no debe impedir que CMPROYECTOSDESK arranque.

    private T ReadEnum<T>(IReadOnlyDictionary<string, string> values, string key, T fallback)
        where T : struct, Enum =>
        values.TryGetValue(key, out var raw) && Enum.TryParse<T>(raw, ignoreCase: true, out var parsed)
            ? parsed
            : Warn(key, fallback);

    /// <summary>Un texto guardado vacío se trata como ausente y cae al valor por defecto.</summary>
    private string ReadText(IReadOnlyDictionary<string, string> values, string key, string fallback) =>
        values.TryGetValue(key, out var raw) && raw.Length > 0 ? raw : Warn(key, fallback);

    private int ReadInt(IReadOnlyDictionary<string, string> values, string key, int fallback) =>
        values.TryGetValue(key, out var raw)
        && int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : Warn(key, fallback);

    private double ReadDouble(IReadOnlyDictionary<string, string> values, string key, double fallback) =>
        values.TryGetValue(key, out var raw)
        && double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : Warn(key, fallback);

    private bool ReadBool(IReadOnlyDictionary<string, string> values, string key, bool fallback) =>
        values.TryGetValue(key, out var raw)
            ? raw is "1" or "true" or "True"
            : Warn(key, fallback);

    private T Warn<T>(string key, T fallback)
    {
        _logger.LogDebug("Ajuste «{Key}» ausente o ilegible; se usa {Fallback}.", key, fallback);
        return fallback;
    }
}
