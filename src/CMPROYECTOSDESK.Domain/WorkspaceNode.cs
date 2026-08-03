namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Nodo del árbol jerárquico (§5). Un nodo puede ser una rama con hijos ilimitados
/// o una hoja que apunta a un <see cref="WorkspaceResource"/>.
/// </summary>
public sealed class WorkspaceNode
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>Padre en el árbol. <c>null</c> para los nodos raíz.</summary>
    public Guid? ParentId { get; set; }

    public NodeType NodeType { get; set; } = NodeType.Branch;

    /// <summary>Nombre que el usuario ve y edita. Nunca se sobrescribe automáticamente (§7).</summary>
    public string CustomName { get; set; } = string.Empty;

    /// <summary>Título real del recurso en el momento de crearlo, solo informativo.</summary>
    public string? OriginalName { get; set; }

    /// <summary>Clave del icono Fluent o ruta a un icono personalizado.</summary>
    public string? Icon { get; set; }

    /// <summary>Color de acento del nodo en formato #AARRGGBB. <c>null</c> = color del tema.</summary>
    public string? Color { get; set; }

    /// <summary>
    /// Orden dentro de su rama. Se asigna con huecos (100, 200, 300…) para que reordenar
    /// con drag &amp; drop reescriba una sola fila en vez de toda la rama.
    /// </summary>
    public int SortOrder { get; set; }

    public bool IsExpanded { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;

    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;

    /// <summary>
    /// Profundidad en el árbol (raíz = 0). Es un valor derivado: se calcula al construir
    /// el árbol y no se persiste, para que mover una rama no obligue a reescribir sus hijos.
    /// </summary>
    public int Depth { get; set; }

    /// <summary>
    /// Papel especial del nodo, si tiene alguno.
    ///
    /// Va en un campo propio y no se deduce del nombre a propósito: si dependiera del
    /// texto, renombrar «Nuevo» a «Pendiente» dejaría la columna desprotegida.
    /// </summary>
    public NodeRole Role { get; set; } = NodeRole.None;

    /// <summary>
    /// El nodo es de sistema: no se puede quitar ni meter dentro de otra rama. Se deriva
    /// del papel para que no puedan contradecirse.
    /// </summary>
    public bool IsProtected => Role != NodeRole.None;

    /// <summary>Es una columna del tablero: Nuevo, En proceso o Completado.</summary>
    public bool IsBoardColumn => Role == NodeRole.BoardColumn;

    /// <summary>Es la raíz del entorno común de datos.</summary>
    public bool IsEnvironmentRoot => Role == NodeRole.EnvironmentRoot;

    /// <summary>Es la tarjeta del kanban, la que envuelve a las tres columnas.</summary>
    public bool IsBoardGroup => Role == NodeRole.BoardGroup;

    /// <summary>Recurso asociado. <c>null</c> en ramas puras y separadores.</summary>
    public WorkspaceResource? Resource { get; set; }

    public bool IsBranch => NodeType is NodeType.Branch or NodeType.Session or NodeType.Group;
}
