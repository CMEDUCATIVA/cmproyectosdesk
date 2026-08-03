using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Vista inmutable del árbol construida a partir de la lista plana de nodos (§5).
///
/// Los nodos guardan solo su <c>ParentId</c>; la jerarquía se deduce aquí. Tenerla en un
/// índice permite responder «¿es este nodo descendiente de aquel?» sin recorrer la base de
/// datos, que es la pregunta que evita los ciclos en cada arrastre (§8).
/// </summary>
public sealed class TreeSnapshot
{
    private readonly Dictionary<Guid, WorkspaceNode> _byId;
    private readonly Dictionary<Guid, List<WorkspaceNode>> _childrenByParent;
    private readonly List<WorkspaceNode> _roots;

    public TreeSnapshot(IEnumerable<WorkspaceNode> nodes)
    {
        ArgumentNullException.ThrowIfNull(nodes);

        All = nodes.ToList();
        _byId = All.ToDictionary(n => n.Id);
        _childrenByParent = new Dictionary<Guid, List<WorkspaceNode>>();
        _roots = new List<WorkspaceNode>();

        foreach (var node in All.OrderBy(n => n.SortOrder))
        {
            if (node.ParentId is { } parentId && _byId.ContainsKey(parentId))
            {
                if (!_childrenByParent.TryGetValue(parentId, out var siblings))
                {
                    siblings = new List<WorkspaceNode>();
                    _childrenByParent[parentId] = siblings;
                }

                siblings.Add(node);
            }
            else
            {
                // Un nodo cuyo padre ya no existe se trata como raíz en vez de perderse:
                // es preferible verlo en el panel y poder moverlo a que desaparezca.
                _roots.Add(node);
            }
        }

        // El entorno común va siempre el primero, pase lo que pase con su orden guardado.
        //
        // No es una preferencia estética: es la cabecera de su sección y de ella cuelga el
        // botón de vincular ventana. Como se dibuja igual que una fila del árbol, un arrastre
        // de tres píxeles con el botón pulsado —al ir a pulsarla, sin querer— la mandaba al
        // fondo del panel, y desde ahí no hay forma evidente de devolverla arriba. Fijarla
        // aquí, al construir la fotografía, hace que se recoloque sola aunque su orden en la
        // base de datos haya quedado tocado.
        var environment = _roots.FindIndex(n => n.IsEnvironmentRoot);

        if (environment > 0)
        {
            var root = _roots[environment];
            _roots.RemoveAt(environment);
            _roots.Insert(0, root);
        }

        // Y el kanban va siempre el último, por el mismo motivo del revés: es el final del
        // recorrido y crece según se le van soltando cosas dentro. En medio del panel, cada
        // recurso que le añadieras empujaría hacia abajo tus carpetas.
        var board = _roots.FindIndex(n => n.IsBoardGroup);

        if (board >= 0 && board != _roots.Count - 1)
        {
            var root = _roots[board];
            _roots.RemoveAt(board);
            _roots.Add(root);
        }

        foreach (var root in _roots)
        {
            AssignDepth(root, 0);
        }
    }

    public IReadOnlyList<WorkspaceNode> All { get; }

    public IReadOnlyList<WorkspaceNode> Roots => _roots;

    public int Count => All.Count;

    public WorkspaceNode? Find(Guid id) => _byId.GetValueOrDefault(id);

    /// <summary>Hijos directos, en orden. <c>null</c> devuelve las raíces.</summary>
    public IReadOnlyList<WorkspaceNode> ChildrenOf(Guid? parentId)
    {
        if (parentId is not { } id)
        {
            return _roots;
        }

        return _childrenByParent.TryGetValue(id, out var children)
            ? children
            : Array.Empty<WorkspaceNode>();
    }

    /// <summary>Cadena de padres hasta la raíz, del más cercano al más lejano.</summary>
    public IEnumerable<WorkspaceNode> AncestorsOf(Guid id)
    {
        var current = Find(id);
        var guard = 0;

        while (current?.ParentId is { } parentId)
        {
            // Tope de seguridad: si un ciclo llegara a colarse en la base de datos, esto
            // impide que el recorrido se quede girando para siempre.
            if (++guard > All.Count)
            {
                yield break;
            }

            var parent = Find(parentId);
            if (parent is null)
            {
                yield break;
            }

            yield return parent;
            current = parent;
        }
    }

    /// <summary>Toda la descendencia, en recorrido en profundidad.</summary>
    public IEnumerable<WorkspaceNode> DescendantsOf(Guid id)
    {
        foreach (var child in ChildrenOf(id))
        {
            yield return child;

            foreach (var descendant in DescendantsOf(child.Id))
            {
                yield return descendant;
            }
        }
    }

    /// <summary>
    /// Comprobación clave del drag &amp; drop: soltar una rama dentro de su propia
    /// descendencia crearía un ciclo y dejaría el árbol inconsistente (§8).
    /// </summary>
    public bool IsDescendantOf(Guid nodeId, Guid possibleAncestorId) =>
        AncestorsOf(nodeId).Any(a => a.Id == possibleAncestorId);

    public int DepthOf(Guid id) => Find(id)?.Depth ?? 0;

    private void AssignDepth(WorkspaceNode node, int depth)
    {
        node.Depth = depth;

        foreach (var child in ChildrenOf(node.Id))
        {
            AssignDepth(child, depth + 1);
        }
    }
}
