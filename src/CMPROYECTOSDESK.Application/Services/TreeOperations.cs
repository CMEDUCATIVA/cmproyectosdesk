using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Reglas del movimiento de nodos (§8). Es código puro, sin base de datos ni interfaz: el
/// drag &amp; drop es la operación más fácil de romper del panel, así que su lógica se
/// mantiene aparte para poder probarla entera.
/// </summary>
public static class TreeOperations
{
    /// <summary>
    /// Separación entre posiciones consecutivas. Los huecos permiten añadir al final sin
    /// tocar a los hermanos; un movimiento sí renumera la lista de destino, que es corta.
    /// </summary>
    public const int SortOrderGap = 100;

    /// <summary>Posición para un nodo nuevo al final de la rama indicada.</summary>
    public static int NextSortOrder(TreeSnapshot snapshot, Guid? parentId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var siblings = snapshot.ChildrenOf(parentId);
        return siblings.Count == 0
            ? SortOrderGap
            : siblings.Max(s => s.SortOrder) + SortOrderGap;
    }

    /// <summary>
    /// Calcula el movimiento sin ejecutarlo: devuelve si es válido y, si lo es, las
    /// reubicaciones exactas que hay que guardar. Separar el cálculo de la escritura
    /// permite que la vista pinte el indicador de destino válido o inválido mientras el
    /// usuario arrastra, usando el mismo criterio que se aplicará al soltar.
    /// </summary>
    /// <param name="insertIndex">
    /// Posición dentro de los hermanos de destino, ya sin contar el nodo que se mueve.
    /// Un valor negativo o mayor que la cuenta se ajusta a los extremos.
    /// </param>
    public static MovePlan PlanMove(
        TreeSnapshot snapshot, Guid movingId, Guid? newParentId, int insertIndex)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var moving = snapshot.Find(movingId);
        if (moving is null)
        {
            return MovePlan.Invalid("El nodo que se mueve ya no existe.");
        }

        // El entorno común no se mueve. No es una fila del usuario: es la cabecera de su
        // sección, con el botón de vincular ventana colgando debajo, y va siempre arriba del
        // todo. Se dibuja como una fila más, así que sin esta regla un arrastre de tres
        // píxeles —al ir a pulsarla— la mandaba al fondo del panel.
        if (moving.IsEnvironmentRoot)
        {
            return MovePlan.Invalid("El entorno común de datos va siempre arriba y no se mueve.");
        }

        // El kanban tampoco. Es la tarjeta que envuelve a las tres columnas y va al final del
        // panel; arrastrarla a mitad de camino dejaría el tablero partiendo la lista.
        if (moving.IsBoardGroup)
        {
            return MovePlan.Invalid("El kanban va siempre abajo del todo y no se mueve.");
        }

        // Y dentro de la tarjeta solo caben sus columnas: soltar ahí un archivo o una carpeta
        // dejaría un elemento suelto entre las tres columnas, sin pertenecer a ninguna.
        if (newParentId is { } group && snapshot.Find(group) is { IsBoardGroup: true }
            && !moving.IsBoardColumn)
        {
            return MovePlan.Invalid(
                "Dentro del kanban solo van sus columnas. Suelta el recurso en una de ellas.");
        }

        // Una columna vive dentro del kanban y en ningún otro sitio. Se pueden reordenar
        // entre ellas, que es lo que da sentido a un tablero, pero no salirse de la tarjeta
        // ni meterse dentro de una carpeta del usuario.
        if (moving.IsBoardColumn)
        {
            var dentroDelKanban = newParentId is { } destino
                && snapshot.Find(destino) is { IsBoardGroup: true };

            return dentroDelKanban
                ? Reorder(snapshot, moving, newParentId, insertIndex)
                : MovePlan.Invalid("Las columnas del tablero viven dentro del kanban.");
        }

        // El resto de nodos de sistema no se meten en ninguna parte.
        if (moving.IsProtected && newParentId is not null)
        {
            return MovePlan.Invalid("Los elementos fijos van siempre en el nivel principal.");
        }

        if (newParentId is { } target && snapshot.Find(target) is { IsProtected: true } && moving.IsBranch)
        {
            return MovePlan.Invalid("En una columna del tablero solo caben recursos, no ramas.");
        }

        if (newParentId is { } parentId)
        {
            if (parentId == movingId)
            {
                return MovePlan.Invalid("Una rama no puede contenerse a sí misma.");
            }

            var parent = snapshot.Find(parentId);
            if (parent is null)
            {
                return MovePlan.Invalid("La rama de destino ya no existe.");
            }

            if (!parent.IsBranch)
            {
                return MovePlan.Invalid("Solo las ramas pueden contener otros elementos.");
            }

            if (snapshot.IsDescendantOf(parentId, movingId))
            {
                return MovePlan.Invalid("No se puede mover una rama dentro de uno de sus descendientes.");
            }
        }

        return Reorder(snapshot, moving, newParentId, insertIndex);
    }

    /// <summary>
    /// Recoloca el nodo entre sus nuevos hermanos y devuelve solo lo que cambia de sitio.
    ///
    /// Está separado del resto porque lo usan dos caminos: el movimiento normal y el de las
    /// columnas del tablero, que se reordenan entre ellas dentro del kanban.
    /// </summary>
    private static MovePlan Reorder(
        TreeSnapshot snapshot, WorkspaceNode moving, Guid? newParentId, int insertIndex)
    {
        // Los hermanos de destino sin el nodo movido: si se queda en la misma rama, hay que
        // sacarlo de la lista antes de insertarlo, o el índice se desplazaría una posición.
        var siblings = snapshot.ChildrenOf(newParentId)
            .Where(s => s.Id != moving.Id)
            .ToList();

        var index = Math.Clamp(insertIndex, 0, siblings.Count);
        siblings.Insert(index, moving);

        var placements = new List<NodePlacement>();

        for (var i = 0; i < siblings.Count; i++)
        {
            var sibling = siblings[i];
            var order = (i + 1) * SortOrderGap;

            // Solo se escribe lo que de verdad cambia.
            if (sibling.SortOrder != order || sibling.ParentId != newParentId)
            {
                placements.Add(new NodePlacement(sibling.Id, newParentId, order));
            }
        }

        return MovePlan.Valid(placements);
    }
}

/// <summary>Resultado de planificar un movimiento.</summary>
public sealed class MovePlan
{
    private MovePlan(bool isValid, string? reason, IReadOnlyList<NodePlacement> placements)
    {
        IsValid = isValid;
        Reason = reason;
        Placements = placements;
    }

    public bool IsValid { get; }

    /// <summary>Motivo del rechazo, listo para mostrarse al usuario.</summary>
    public string? Reason { get; }

    public IReadOnlyList<NodePlacement> Placements { get; }

    /// <summary>El movimiento es válido pero no cambia nada: no hay que escribir.</summary>
    public bool IsNoOp => IsValid && Placements.Count == 0;

    public static MovePlan Valid(IReadOnlyList<NodePlacement> placements) =>
        new(true, null, placements);

    public static MovePlan Invalid(string reason) =>
        new(false, reason, Array.Empty<NodePlacement>());
}
