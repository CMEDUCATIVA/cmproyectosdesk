using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Almacén de la jerarquía (§21, §24). Trabaja siempre con nodos sueltos: construir el
/// árbol a partir de ellos es cosa de <see cref="Services.TreeManagementService"/>, de modo
/// que la persistencia no tiene que saber nada de ramas, ciclos ni profundidades.
/// </summary>
public interface ITreeRepository
{
    /// <summary>
    /// Todos los nodos con su recurso asociado, ya ordenados por rama y posición. Se carga
    /// entero: una jerarquía de miles de nodos son unos pocos cientos de kilobytes, y
    /// tenerla completa evita ir a disco cada vez que se despliega una rama.
    /// </summary>
    Task<IReadOnlyList<WorkspaceNode>> GetAllAsync(CancellationToken cancellationToken = default);

    Task AddAsync(WorkspaceNode node, CancellationToken cancellationToken = default);

    Task UpdateAsync(WorkspaceNode node, CancellationToken cancellationToken = default);

    /// <summary>Borra el nodo y, en cascada, toda su descendencia y sus recursos.</summary>
    Task DeleteAsync(Guid nodeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Aplica un movimiento de drag &amp; drop: varios nodos cambian de padre y de posición
    /// a la vez. Va en una sola transacción para que el árbol nunca quede a medias (§8).
    /// </summary>
    Task ApplyMovesAsync(
        IReadOnlyCollection<NodePlacement> placements,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Guarda solo el recurso de un nodo, sin tocar el nodo.
    ///
    /// Existe por el guardado automático: lo que se aprende de un programa mientras vive
    /// —con qué estaba arrancado, en qué carpeta, con qué ventana— cambia el recurso y nada
    /// más. Pasar por <see cref="UpdateAsync"/> reescribiría también el nombre, el orden y
    /// la fecha de modificación del nodo, y haría parecer editado a mano lo que solo se ha
    /// observado.
    ///
    /// Sobreescribe la fila que ya existe: un recurso por nodo, nunca una fila nueva.
    /// </summary>
    Task UpdateResourceAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default);

    /// <summary>Guarda el estado expandido o contraído de una rama (§9).</summary>
    Task SetExpandedAsync(Guid nodeId, bool isExpanded, CancellationToken cancellationToken = default);

    /// <summary>Guarda el nombre personalizado (§7).</summary>
    Task RenameAsync(Guid nodeId, string customName, CancellationToken cancellationToken = default);
}

/// <summary>Nueva ubicación de un nodo dentro del árbol.</summary>
public readonly record struct NodePlacement(Guid Id, Guid? ParentId, int SortOrder);
