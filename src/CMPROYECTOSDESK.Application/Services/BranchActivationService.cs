using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Trata una rama entera como un espacio de trabajo (§12).
///
/// Activar una rama abre lo que esté cerrado, restaura lo minimizado y trae al frente lo
/// que ya estaba abierto, respetando el orden en el que el usuario colocó los elementos.
/// Desactivarla no cierra nada por su cuenta: quien llama decide si minimizar o cerrar, y
/// el cierre siempre pasa por la vía segura del §20.
/// </summary>
public sealed class BranchActivationService
{
    /// <summary>
    /// Pausa entre aperturas. Lanzar diez programas en el mismo instante satura el disco y
    /// hace que las ventanas se peleen por el primer plano; escalonarlos un poco es lo que
    /// diferencia una restauración ordenada de una avalancha.
    /// </summary>
    private static readonly TimeSpan LaunchStagger = TimeSpan.FromMilliseconds(350);

    private readonly TreeManagementService _tree;
    private readonly ResourceActionService _actions;
    private readonly ResourceStateService _states;
    private readonly ILogger<BranchActivationService> _logger;

    public BranchActivationService(
        TreeManagementService tree,
        ResourceActionService actions,
        ResourceStateService states,
        ILogger<BranchActivationService> logger)
    {
        _tree = tree;
        _actions = actions;
        _states = states;
        _logger = logger;
    }

    /// <summary>Se dispara al terminar cada elemento, para que la interfaz vaya reflejando el avance.</summary>
    public event EventHandler<BranchProgress>? Progress;

    /// <summary>Abre o restaura todos los recursos de la rama, en orden (§12).</summary>
    public async Task<BranchResult> ActivateAsync(
        Guid branchId, CancellationToken cancellationToken = default)
    {
        var resources = CollectResources(branchId);

        if (resources.Count == 0)
        {
            return new BranchResult(0, 0, Array.Empty<string>());
        }

        _logger.LogInformation("Activando rama con {Count} recursos.", resources.Count);

        var succeeded = 0;
        var problems = new List<string>();

        for (var i = 0; i < resources.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var (node, resource) = resources[i];
            Progress?.Invoke(this, new BranchProgress(node.Id, i + 1, resources.Count));

            var result = await _actions.ActivateAsync(resource, cancellationToken).ConfigureAwait(false);

            if (result.Succeeded)
            {
                succeeded++;
                await _tree.UpdateResourceAsync(node, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                problems.Add($"{node.CustomName}: {result.Message ?? "no se pudo abrir"}");
            }

            if (i < resources.Count - 1)
            {
                await Task.Delay(LaunchStagger, cancellationToken).ConfigureAwait(false);
            }
        }

        return new BranchResult(resources.Count, succeeded, problems);
    }

    /// <summary>Minimiza todos los recursos abiertos de la rama, sin cerrar nada (§12).</summary>
    public Task<BranchResult> MinimizeAllAsync(Guid branchId, CancellationToken cancellationToken = default)
    {
        var resources = CollectResources(branchId);
        var succeeded = 0;
        var problems = new List<string>();

        foreach (var (node, resource) in resources)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var result = _actions.Minimize(resource);

            if (result.Succeeded)
            {
                succeeded++;
            }
            else if (result.Message is { } message && _states.Evaluate(resource).IsOpen)
            {
                // Solo se reporta como problema si de verdad había una ventana que minimizar.
                problems.Add($"{node.CustomName}: {message}");
            }
        }

        return Task.FromResult(new BranchResult(resources.Count, succeeded, problems));
    }

    /// <summary>
    /// Cierra todos los recursos de la rama por la vía segura (§20). Los que no se cierren
    /// —normalmente porque piden guardar cambios— se devuelven en la lista de avisos, y no
    /// se insiste sobre ellos.
    /// </summary>
    public async Task<BranchResult> CloseAllAsync(
        Guid branchId, CancellationToken cancellationToken = default)
    {
        var resources = CollectResources(branchId);
        var closed = 0;
        var problems = new List<string>();

        foreach (var (node, resource) in resources)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var report = await _actions.CloseAsync(resource, cancellationToken).ConfigureAwait(false);

            switch (report.Outcome)
            {
                case CloseOutcome.Closed:
                    closed++;
                    await _tree.UpdateResourceAsync(node, cancellationToken).ConfigureAwait(false);
                    break;

                case CloseOutcome.AlreadyGone:
                    break;

                case CloseOutcome.StillOpen:
                    problems.Add(
                        $"No se pudo cerrar {node.CustomName}. Puede haber cambios sin guardar.");
                    break;

                case CloseOutcome.Denied:
                    problems.Add($"Windows no permitió cerrar {node.CustomName}.");
                    break;
            }
        }

        return new BranchResult(resources.Count, closed, problems);
    }

    /// <summary>Estado global de la rama a partir del de sus hijos (§12).</summary>
    public ResourceState GetBranchState(Guid branchId)
    {
        var states = CollectResources(branchId)
            .Select(entry => _states.Evaluate(entry.Resource).State)
            .ToList();

        return ResourceStateService.AggregateBranchState(states);
    }

    /// <summary>
    /// Recursos de la rama en el orden en que el usuario los colocó, incluidas las
    /// subramas. Se ignoran los duplicados: el mismo recurso repetido en dos sitios se abre
    /// una sola vez (§12, «ignorar duplicados»).
    /// </summary>
    private List<(WorkspaceNode Node, WorkspaceResource Resource)> CollectResources(Guid branchId)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<(WorkspaceNode, WorkspaceResource)>();

        foreach (var node in _tree.Current.DescendantsOf(branchId))
        {
            if (node.Resource is not { } resource)
            {
                continue;
            }

            var key = resource.Path ?? resource.Url ?? node.Id.ToString();

            if (seen.Add(key))
            {
                results.Add((node, resource));
            }
        }

        return results;
    }
}

/// <summary>Avance de una operación sobre una rama.</summary>
public readonly record struct BranchProgress(Guid NodeId, int Completed, int Total);

/// <summary>Resumen de una operación sobre una rama.</summary>
public readonly record struct BranchResult(int Total, int Succeeded, IReadOnlyList<string> Problems)
{
    public bool HasProblems => Problems.Count > 0;
}
