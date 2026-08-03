using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Averigua si un recurso ya está abierto, para no duplicarlo (§13).
///
/// La fiabilidad depende del tipo y conviene no fingir lo contrario: en las carpetas se
/// consulta al Explorador y el dato es exacto; en las aplicaciones se comparan procesos;
/// en las páginas web solo puede haber una aproximación, porque una pestaña no es una
/// ventana y ningún navegador está obligado a contar lo que tiene abierto (§14).
/// </summary>
public interface IOpenResourceLocator
{
    /// <summary>
    /// Busca una instancia abierta. Devuelve <c>null</c> si no la encuentra, que no siempre
    /// significa que no exista: significa que CMPROYECTOSDESK no ha podido demostrarlo.
    /// </summary>
    Task<OpenResourceMatch?> FindAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default);

    /// <summary>Comprueba si el destino del recurso sigue existiendo (§15).</summary>
    bool TargetExists(WorkspaceResource resource);
}

/// <summary>Instancia abierta que se corresponde con un recurso guardado.</summary>
public sealed record OpenResourceMatch
{
    public required nint WindowHandle { get; init; }

    public required int ProcessId { get; init; }

    public string? WindowTitle { get; init; }

    /// <summary>
    /// Cómo se ha establecido la correspondencia. Sirve para decidir cuánto fiarse: una
    /// coincidencia exacta de ruta permite actuar sin preguntar; una heurística de título,
    /// no siempre.
    /// </summary>
    public required MatchConfidence Confidence { get; init; }
}

/// <summary>Grado de certeza de una coincidencia (§13).</summary>
public enum MatchConfidence
{
    /// <summary>El sistema ha confirmado la ruta o el identificador exactos.</summary>
    Exact,

    /// <summary>Coinciden el proceso y datos suficientes del documento.</summary>
    Strong,

    /// <summary>Solo coincide el título o el proceso: puede fallar.</summary>
    Heuristic,
}
