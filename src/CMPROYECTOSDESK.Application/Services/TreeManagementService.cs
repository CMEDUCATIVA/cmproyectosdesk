using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Punto único por el que pasa cualquier cambio en la jerarquía (§5, §8, §9).
///
/// Mantiene en memoria la última fotografía del árbol y la reconstruye tras cada
/// operación. Guardar es siempre inmediato —el §8 exige que el nuevo orden llegue a SQLite
/// al soltar, no al cerrar—, así que un corte de luz nunca pierde una reorganización.
/// </summary>
public sealed class TreeManagementService
{
    private readonly ITreeRepository _repository;
    private readonly ILogger<TreeManagementService> _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public TreeManagementService(ITreeRepository repository, ILogger<TreeManagementService> logger)
    {
        _repository = repository;
        _logger = logger;
    }

    /// <summary>Última fotografía cargada. Vacía hasta la primera llamada a <see cref="ReloadAsync"/>.</summary>
    public TreeSnapshot Current { get; private set; } = new(Array.Empty<WorkspaceNode>());

    /// <summary>Se dispara tras cualquier cambio, con la jerarquía ya releída.</summary>
    public event EventHandler<TreeSnapshot>? TreeChanged;

    public async Task<TreeSnapshot> ReloadAsync(CancellationToken cancellationToken = default)
    {
        var nodes = await _repository.GetAllAsync(cancellationToken).ConfigureAwait(false);
        Current = new TreeSnapshot(nodes);

        _logger.LogDebug("Árbol cargado: {Count} nodos.", Current.Count);
        TreeChanged?.Invoke(this, Current);

        return Current;
    }

    /// <summary>
    /// Sustituye el árbol entero por otro. Es lo que hace la importación de una copia.
    ///
    /// Se borra lo que había y se escribe lo nuevo, en ese orden y por raíces: al borrar una
    /// raíz cae toda su descendencia con ella, así que no hace falta ir nodo a nodo. Los
    /// nodos entrantes se guardan de padres a hijos, porque un hijo no puede existir antes
    /// que su padre.
    /// </summary>
    public async Task ReplaceAllAsync(
        IReadOnlyList<WorkspaceNode> nodes, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        foreach (var root in Current.Roots.ToList())
        {
            await _repository.DeleteAsync(root.Id, cancellationToken).ConfigureAwait(false);
        }

        var pending = new Queue<WorkspaceNode>(OrderedForInsert(nodes));

        while (pending.Count > 0)
        {
            await _repository.AddAsync(pending.Dequeue(), cancellationToken).ConfigureAwait(false);
        }

        await ReloadAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation("Árbol sustituido por una copia de {Count} nodos.", nodes.Count);
    }

    /// <summary>
    /// Ordena los nodos de forma que ningún hijo llegue antes que su padre. Un archivo de
    /// copia puede venir en cualquier orden —o editado a mano—, y guardar un hijo huérfano
    /// haría fallar la clave externa.
    /// </summary>
    private static IEnumerable<WorkspaceNode> OrderedForInsert(IReadOnlyList<WorkspaceNode> nodes)
    {
        var byParent = nodes.ToLookup(n => n.ParentId);
        var known = nodes.Select(n => n.Id).ToHashSet();
        var queue = new Queue<WorkspaceNode>();

        // Raíces: las que no tienen padre, y también las que apuntan a un padre que no viene
        // en el archivo. A estas se les quita el padre además de tratarlas como raíz: dejarlo
        // puesto haría fallar la clave externa y se perdería el nodo. Perderlo sería peor que
        // subirlo un nivel.
        foreach (var node in nodes.Where(n => n.ParentId is not { } id || !known.Contains(id)))
        {
            node.ParentId = null;
            queue.Enqueue(node);
        }

        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            yield return node;

            foreach (var child in byParent[node.Id])
            {
                queue.Enqueue(child);
            }
        }
    }

    /// <summary>
    /// Crea una rama vacía al final de la rama indicada (§5). Devuelve <c>null</c> si el
    /// destino es una columna del tablero, que no admite ramas dentro.
    /// </summary>
    public async Task<WorkspaceNode?> CreateBranchAsync(
        Guid? parentId, string name, CancellationToken cancellationToken = default)
    {
        if (parentId is { } id && Current.Find(id) is { IsProtected: true })
        {
            _logger.LogDebug("Se intentó crear una rama dentro de una columna del tablero.");
            return null;
        }

        return await CreateNodeAsync(parentId, name, NodeType.Branch, resource: null, cancellationToken)
            .ConfigureAwait(false);
    }

    /// <summary>Crea un nodo de sistema con un identificador conocido y estable.</summary>
    public async Task<WorkspaceNode> CreateSystemBranchAsync(
        Guid id,
        string name,
        int sortOrder,
        NodeRole role,
        Guid? parentId = null,
        CancellationToken cancellationToken = default)
    {
        var node = new WorkspaceNode
        {
            Id = id,
            ParentId = parentId,
            NodeType = NodeType.Branch,
            CustomName = name,
            SortOrder = sortOrder,

            // El entorno común nace contraído: es una lista larga de menús y desplegarla de
            // entrada taparía el resto del panel.
            IsExpanded = role != NodeRole.EnvironmentRoot,
            Role = role,
        };

        await _repository.AddAsync(node, cancellationToken).ConfigureAwait(false);
        _logger.LogInformation("Nodo de sistema creado: «{Name}» ({Role}).", name, role);

        return node;
    }

    /// <summary>
    /// Mete un nodo de sistema dentro de otro sin pasar por las reglas del arrastre.
    ///
    /// Lo usa el arranque para recoger dentro del kanban las columnas que quedaron sueltas en
    /// los paneles anteriores. No es una operación del usuario: las reglas de movimiento
    /// prohíben mover una columna, y con razón, pero esta reorganización la hace el programa.
    /// </summary>
    public async Task AdoptAsync(
        Guid childId, Guid parentId, CancellationToken cancellationToken = default)
    {
        if (Current.Find(childId) is not { } child || Current.Find(parentId) is null)
        {
            return;
        }

        child.ParentId = parentId;
        await _repository.UpdateAsync(child, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Crea un nodo hoja con su recurso asociado (§6).</summary>
    public Task<WorkspaceNode> CreateResourceAsync(
        Guid? parentId,
        string name,
        WorkspaceResource resource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);
        return CreateNodeAsync(parentId, name, NodeType.Resource, resource, cancellationToken);
    }

    /// <summary>
    /// Crea un recurso suelto en el nivel principal y lo deja el primero de la lista.
    ///
    /// Suelto y arriba a propósito. Cuando alguien añade algo todavía no ha decidido dónde
    /// va; meterlo dentro de lo que estuviera seleccionado lo escondía en una rama que a
    /// veces ni estaba abierta, y quien lo añadía no volvía a verlo. Arriba del todo se ve,
    /// y de ahí se arrastra a donde toque, que es una decisión aparte.
    ///
    /// La única excepción es el entorno común de datos: es una cabecera fija y nada se
    /// coloca por encima de ella.
    /// </summary>
    public async Task<WorkspaceNode> CreateLooseResourceAsync(
        string name, WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var node = await CreateNodeAsync(null, name, NodeType.Resource, resource, cancellationToken)
            .ConfigureAwait(false);

        var roots = Current.Roots;
        var index = roots.Count > 0 && roots[0].IsEnvironmentRoot ? 1 : 0;

        // El movimiento renumera la lista principal, que es corta, así que no hay que
        // buscarle hueco entre las posiciones existentes.
        await MoveAsync(node.Id, null, index, cancellationToken).ConfigureAwait(false);

        return Current.Find(node.Id) ?? node;
    }

    private async Task<WorkspaceNode> CreateNodeAsync(
        Guid? parentId,
        string name,
        NodeType nodeType,
        WorkspaceResource? resource,
        CancellationToken cancellationToken)
    {
        var node = new WorkspaceNode
        {
            ParentId = parentId,
            NodeType = nodeType,
            CustomName = string.IsNullOrWhiteSpace(name) ? "Sin nombre" : name.Trim(),

            // Una rama recién creada nace abierta: el usuario acaba de pedirla y lo
            // siguiente que hará es meter algo dentro.
            IsExpanded = nodeType != NodeType.Resource,
            Resource = resource,
        };

        if (resource is not null)
        {
            resource.NodeId = node.Id;
        }

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            // La posición se calcula dentro del cerrojo: si dos altas coincidieran, ambas
            // acabarían con el mismo número de orden.
            node.SortOrder = TreeOperations.NextSortOrder(Current, parentId);

            await _repository.AddAsync(node, cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Creado {Type} «{Name}».", nodeType, node.CustomName);
        }
        finally
        {
            _gate.Release();
        }

        await ReloadAsync(cancellationToken).ConfigureAwait(false);

        // Se devuelve la instancia releída y no la recién construida: es la que lleva la
        // profundidad ya calculada. Se busca por Id, nunca por nombre, porque puede haber
        // varios nodos llamados igual en ramas distintas.
        return Current.Find(node.Id) ?? node;
    }

    /// <summary>Cambia el nombre personalizado sin tocar el título real del recurso (§7).</summary>
    public async Task RenameAsync(
        Guid nodeId, string newName, CancellationToken cancellationToken = default)
    {
        var trimmed = newName?.Trim();

        if (string.IsNullOrEmpty(trimmed))
        {
            // Un nombre vacío dejaría una fila invisible en el panel; se ignora el cambio.
            _logger.LogDebug("Se descarta un renombrado vacío del nodo {Id}.", nodeId);
            return;
        }

        await _repository.RenameAsync(nodeId, trimmed, cancellationToken).ConfigureAwait(false);
        await ReloadAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Guarda el estado expandido de una rama para que sobreviva al reinicio (§9).</summary>
    public async Task SetExpandedAsync(
        Guid nodeId, bool isExpanded, CancellationToken cancellationToken = default)
    {
        var node = Current.Find(nodeId);
        if (node is null || node.IsExpanded == isExpanded)
        {
            return;
        }

        node.IsExpanded = isExpanded;

        // Expandir es una acción muy frecuente y no altera la estructura: se guarda pero no
        // se relee el árbol entero, que sería un desperdicio en cada clic.
        await _repository.SetExpandedAsync(nodeId, isExpanded, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Guarda los cambios del recurso de un nodo: ruta corregida, última apertura, handle
    /// aprendido. No recarga el árbol porque la estructura no cambia.
    /// </summary>
    public Task UpdateResourceAsync(WorkspaceNode node, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _repository.UpdateAsync(node, cancellationToken);
    }

    /// <summary>
    /// Elimina el nodo y toda su descendencia. Devuelve <c>false</c> si es una columna del
    /// tablero, que no se puede quitar.
    /// </summary>
    public async Task<bool> DeleteAsync(Guid nodeId, CancellationToken cancellationToken = default)
    {
        var node = Current.Find(nodeId);

        if (node is { IsProtected: true })
        {
            _logger.LogDebug("Se intentó quitar la columna protegida «{Name}».", node.CustomName);
            return false;
        }

        var descendants = node is null ? 0 : Current.DescendantsOf(nodeId).Count();

        await _repository.DeleteAsync(nodeId, cancellationToken).ConfigureAwait(false);
        await ReloadAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Quitado del panel «{Name}» y {Count} elementos que colgaban de él.",
            node?.CustomName ?? nodeId.ToString(),
            descendants);

        return true;
    }

    /// <summary>
    /// Comprueba un movimiento sin ejecutarlo. La vista lo usa mientras se arrastra para
    /// decidir si el destino es válido (§8).
    /// </summary>
    public MovePlan PlanMove(Guid movingId, Guid? newParentId, int insertIndex) =>
        TreeOperations.PlanMove(Current, movingId, newParentId, insertIndex);

    /// <summary>Ejecuta el movimiento y lo guarda de inmediato (§8).</summary>
    public async Task<MovePlan> MoveAsync(
        Guid movingId, Guid? newParentId, int insertIndex, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

        MovePlan plan;

        try
        {
            plan = TreeOperations.PlanMove(Current, movingId, newParentId, insertIndex);

            if (!plan.IsValid)
            {
                _logger.LogDebug("Movimiento rechazado: {Reason}", plan.Reason);
                return plan;
            }

            if (plan.IsNoOp)
            {
                return plan;
            }

            await _repository.ApplyMovesAsync(plan.Placements, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }

        await ReloadAsync(cancellationToken).ConfigureAwait(false);
        return plan;
    }
}
