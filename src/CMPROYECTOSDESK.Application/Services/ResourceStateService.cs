using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Determina el estado real de cada recurso (§10).
///
/// El requisito es explícito en esto: «no depender únicamente del estado almacenado». Aquí
/// no se guarda ningún estado; se calcula preguntando al sistema cada vez. Lo que sí se
/// guarda —el último handle, el último proceso— son pistas para acelerar la búsqueda, y se
/// verifican antes de creerlas.
/// </summary>
public sealed class ResourceStateService
{
    private readonly IWindowMatcher _matcher;
    private readonly IOpenResourceLocator _locator;
    private readonly IWindowController _windows;
    private readonly ILogger<ResourceStateService> _logger;

    public ResourceStateService(
        IWindowMatcher matcher,
        IOpenResourceLocator locator,
        IWindowController windows,
        ILogger<ResourceStateService> logger)
    {
        _matcher = matcher;
        _locator = locator;
        _windows = windows;
        _logger = logger;
    }

    /// <summary>
    /// Estado de un recurso concreto, con la ventana encontrada si la hay.
    /// </summary>
    /// <param name="snapshot">
    /// Fotografía compartida de las ventanas abiertas. Al comprobar varios recursos de una
    /// tanda hay que pasarles la misma: si cada uno mirase la suya, tomada un instante
    /// después, el orden de profundidad habría cambiado y dos filas del mismo programa
    /// podrían resolver a ventanas distintas en la misma pasada.
    /// </param>
    public ResourceStatus Evaluate(
        WorkspaceResource resource, IReadOnlyList<WindowReference>? snapshot = null)
    {
        ArgumentNullException.ThrowIfNull(resource);

        // Lo primero, ¿existe todavía el destino? Un archivo borrado no puede estar abierto
        // ni cerrado: está roto, y eso manda sobre cualquier otra consideración (§15).
        if (!_locator.TargetExists(resource))
        {
            // Se distingue «ya no está» de «nunca supimos con qué abrirlo». Una ventana
            // vinculada de la que no se pudo guardar el ejecutable —procesos protegidos,
            // sobre todo— no ha desaparecido: es que no hay con qué volver a abrirla, y eso
            // es un vínculo perdido. Lo demás sí es un destino que estaba y ya no está.
            return new ResourceStatus(
                resource.ResourceType == ResourceType.OpenWindow
                && string.IsNullOrWhiteSpace(resource.Path)
                    ? ResourceState.Unlinked
                    : ResourceState.NotFound,
                null);
        }

        try
        {
            var match = resource.ResourceType == ResourceType.OpenWindow
                ? _matcher.Match(resource, snapshot)
                : _matcher.Match(resource, snapshot) ?? FindByShell(resource);

            if (match is null)
            {
                // Sin ventana localizable, pero con su destino intacto: está cerrado.
                //
                // Antes esto se declaraba «vínculo perdido» y se pintaba en rojo por el mero
                // hecho de venir de una ventana. Era falso: el ejecutable sigue en su sitio
                // —lo acaba de confirmar la comprobación de arriba— y pulsar la fila lo
                // vuelve a abrir. Decir que está roto algo que se abre con un clic es
                // mentirle al usuario sobre lo que el panel puede hacer.
                return new ResourceStatus(ResourceState.Closed, null);
            }

            var state = _windows.IsMinimized(match.WindowHandle)
                ? ResourceState.Minimized
                : ResourceState.Active;

            return new ResourceStatus(state, match);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo evaluar el estado de un recurso.");
            return new ResourceStatus(ResourceState.Error, null);
        }
    }

    private OpenResourceMatch? FindByShell(WorkspaceResource resource)
    {
        // Para carpetas y programas hay vías más exactas que la coincidencia por ventana:
        // preguntarle al Explorador o mirar los procesos vivos.
        return _locator.FindAsync(resource).GetAwaiter().GetResult();
    }

    /// <summary>
    /// Estado global de una rama a partir del de sus hijos (§12): activa si todos lo están,
    /// cerrada si ninguno, parcial en medio.
    /// </summary>
    public static ResourceState AggregateBranchState(IReadOnlyCollection<ResourceState> childStates)
    {
        ArgumentNullException.ThrowIfNull(childStates);

        // Solo cuentan los hijos que representan algo abrible: las subramas vacías y los
        // separadores no deben inclinar la balanza.
        var relevant = childStates
            .Where(s => s is not ResourceState.NotFound and not ResourceState.Error)
            .ToList();

        if (relevant.Count == 0)
        {
            return childStates.Any(s => s is ResourceState.NotFound or ResourceState.Error)
                ? ResourceState.Error
                : ResourceState.Closed;
        }

        var open = relevant.Count(s => s is ResourceState.Active or ResourceState.Minimized);

        if (open == 0)
        {
            return ResourceState.Closed;
        }

        return open == relevant.Count ? ResourceState.Active : ResourceState.PartiallyActive;
    }
}

/// <summary>Estado de un recurso junto con la ventana que lo respalda, si existe.</summary>
public readonly record struct ResourceStatus(ResourceState State, OpenResourceMatch? Window)
{
    public bool IsOpen => State is ResourceState.Active or ResourceState.Minimized;
}
