using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Abre recursos: archivos, carpetas, páginas y aplicaciones (§11, §14, §15).</summary>
public interface IResourceLauncher
{
    Task<LaunchResult> LaunchAsync(
        WorkspaceResource resource,
        LaunchOptions options,
        CancellationToken cancellationToken = default);
}

/// <summary>Cómo debe comportarse una apertura concreta.</summary>
public sealed record LaunchOptions
{
    /// <summary>
    /// Qué hacer si el recurso ya está abierto. Si es <c>null</c>, manda lo guardado en el
    /// propio recurso, y en su defecto la preferencia general del usuario (§13).
    /// </summary>
    public OpenBehavior? OpenBehavior { get; init; }

    /// <summary>Abrir la página en modo aplicación, sin barra de direcciones (§14).</summary>
    public bool AppMode { get; init; }

    /// <summary>Abrir la página en una ventana privada (§14).</summary>
    public bool Private { get; init; }

    public static LaunchOptions Default { get; } = new();
}

/// <summary>Qué ha pasado al intentar abrir.</summary>
public enum LaunchOutcome
{
    /// <summary>Se ha lanzado algo nuevo.</summary>
    Launched,

    /// <summary>Ya estaba abierto y se ha traído al frente (§13).</summary>
    BroughtToFront,

    /// <summary>Ya estaba abierto y el usuario ha decidido no abrir otra copia.</summary>
    AlreadyOpen,

    /// <summary>La ruta o el destino ya no existe (§15).</summary>
    NotFound,

    /// <summary>El usuario ha cancelado en el diálogo de confirmación.</summary>
    Cancelled,

    /// <summary>El shell o el proceso han devuelto un error.</summary>
    Failed,
}

/// <summary>Resultado de una apertura, con lo aprendido sobre la ventana resultante.</summary>
public sealed record LaunchResult
{
    public required LaunchOutcome Outcome { get; init; }

    /// <summary>Explicación para el usuario cuando algo no ha salido como esperaba.</summary>
    public string? Message { get; init; }

    public int? ProcessId { get; init; }

    public long? WindowHandle { get; init; }

    public bool Succeeded => Outcome is LaunchOutcome.Launched
        or LaunchOutcome.BroughtToFront
        or LaunchOutcome.AlreadyOpen;

    public static LaunchResult Ok(LaunchOutcome outcome, int? processId = null, long? handle = null) =>
        new() { Outcome = outcome, ProcessId = processId, WindowHandle = handle };

    public static LaunchResult Error(LaunchOutcome outcome, string message) =>
        new() { Outcome = outcome, Message = message };
}
