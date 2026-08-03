using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;

namespace CMPROYECTOSDESK.App.ViewModels;

/// <summary>
/// Lo que se hace con un recurso: abrirlo, traerlo al frente, minimizarlo, cerrarlo,
/// reparar su ruta cuando se ha perdido, y las mismas acciones sobre una rama entera.
/// </summary>
public partial class PanelViewModel
{
    // ------------------------------------------------- Botón inteligente (§10, §11)

    /// <summary>
    /// Acción principal del recurso. Lo que hace depende del estado real en el momento de
    /// pulsar: abrir si está cerrado, restaurar si está minimizado, minimizar si está a la
    /// vista (§11).
    /// </summary>
    [RelayCommand]
    private async Task ToggleResourceAsync(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;

        if (target?.Resource is not { } resource)
        {
            return;
        }

        // Un segundo clic mientras trabaja no hace nada. Es lo que evita que quien no ve
        // respuesta insista y acabe abriendo el archivo tres veces.
        if (target.IsBusy)
        {
            return;
        }

        var repair = false;

        // Si lo que toca es abrir, el distintivo lo dice ya, antes de lanzar nada. Esperar a
        // que el programa conteste era dejar el cartel en «Cerrado» durante todo el arranque:
        // el usuario veía lo mismo que antes de pulsar y volvía a pulsar.
        if (target.MainAction == ResourceAction.Open)
        {
            target.BeginOpening();
        }

        await RunWithProgressAsync(target, async () =>
        {
            var result = await _actions.ToggleAsync(resource).ConfigureAwait(true);

            // Y si no era abrir —o no se pudo—, se retira el margen enseguida: mejor un
            // cartel que corrige que uno que insiste.
            if (result.Action != ResourceAction.Open || !result.Succeeded)
            {
                target.EndOpening();
            }

            if (result.Action == ResourceAction.Repair)
            {
                repair = true;
                return;
            }

            if (!result.Succeeded && result.Message is { Length: > 0 } message)
            {
                StatusMessage = message;
                _dialogs.ShowError(message);
            }
            else
            {
                // Al minimizar se suelta la selección. El gesto es «pulso y viene al frente,
                // vuelvo a pulsar y se va»: dejar la fila resaltada después de mandarla
                // abajo daría a entender que sigue siendo la fila activa, y no lo es.
                if (result.Action == ResourceAction.Minimize)
                {
                    target.IsSelected = false;

                    if (ReferenceEquals(SelectedNode, target))
                    {
                        SelectedNode = null;
                    }
                }

                StatusMessage = result.Action switch
                {
                    ResourceAction.Open => $"Abriendo «{target.DisplayName}»…",
                    ResourceAction.Restore => $"«{target.DisplayName}» al frente.",
                    ResourceAction.Minimize => $"«{target.DisplayName}» minimizado.",
                    _ => StatusMessage,
                };
            }

            await _tree.UpdateResourceAsync(target.Model).ConfigureAwait(true);
        }).ConfigureAwait(true);

        // El diálogo de ruta rota se abre fuera de la barra de progreso: es una conversación
        // con el usuario, no una espera, y no tendría sentido dejarla girando debajo.
        if (repair)
        {
            await HandleBrokenResourceAsync(target, resource).ConfigureAwait(true);
            return;
        }

        await RefreshStatesAsync().ConfigureAwait(true);

        if (target.IsOpeningExpected)
        {
            // Sin esperar: el «Abriendo» ya está puesto y esto solo se encarga de quitarlo
            // cuando la ventana aparezca.
            _ = WatchOpeningAsync(target);
        }
    }

    /// <summary>
    /// Vigila un recurso recién lanzado hasta que tenga ventana.
    ///
    /// El panel no comprueba estados por su cuenta cada pocos segundos —eso sería recorrer
    /// todas las ventanas del escritorio sin que nadie lo haya pedido—, así que sin esta
    /// vigilancia el distintivo se quedaría en «Abriendo» hasta el siguiente clic. Las
    /// esperas son crecientes: casi todo abre en el primer segundo y lo que tarda, tarda.
    /// </summary>
    private static readonly int[] OpeningChecks = [700, 800, 1_000, 1_500, 2_500, 4_000, 6_000];

    private async Task WatchOpeningAsync(NodeViewModel node)
    {
        foreach (var wait in OpeningChecks)
        {
            await Task.Delay(wait).ConfigureAwait(true);

            // Otra acción sobre la misma fila manda: si ya no se espera nada, se deja estar.
            if (!node.IsOpeningExpected)
            {
                return;
            }

            await RefreshStatesAsync().ConfigureAwait(true);

            if (node.State != ResourceState.Opening)
            {
                return;
            }
        }
    }

    /// <summary>Cierre seguro de un recurso: nunca mata el proceso (§20).</summary>
    [RelayCommand]
    private async Task CloseResourceAsync(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;

        if (target?.Resource is not { } resource)
        {
            return;
        }

        target.IsBusy = true;
        target.State = ResourceState.Closing;

        try
        {
            var report = await _actions.CloseAsync(resource).ConfigureAwait(true);

            StatusMessage = report.Outcome switch
            {
                CloseOutcome.Closed => $"«{target.DisplayName}» cerrado.",
                CloseOutcome.AlreadyGone => "No estaba abierto.",
                CloseOutcome.Denied => "Windows no permitió cerrarlo.",
                _ => $"«{target.DisplayName}» sigue abierto.",
            };

            if (report.NeedsAttention)
            {
                // La ficha se queda en el panel pase lo que pase: cerrar no borra (§11).
                _dialogs.ShowError(
                    $"No se pudo cerrar «{target.DisplayName}».\n\n" +
                    "Es probable que tenga un documento pendiente de guardar y esté esperando tu respuesta.");
            }

            await _tree.UpdateResourceAsync(target.Model).ConfigureAwait(true);
        }
        finally
        {
            target.IsBusy = false;
        }

        await RefreshStatesAsync().ConfigureAwait(true);
    }


    // ------------------------------------------------- Ramas como espacios (§12)

    /// <summary>Abre o restaura todo lo que cuelga de la rama (§12).</summary>
    [RelayCommand]
    private async Task ActivateBranchAsync(NodeViewModel? node)
    {
        var branch = node ?? SelectedNode;

        if (branch is null || !branch.IsBranch)
        {
            return;
        }

        branch.IsBusy = true;
        StatusMessage = $"Activando «{branch.DisplayName}»…";

        try
        {
            var result = await _branches.ActivateAsync(branch.Id).ConfigureAwait(true);

            StatusMessage = result.Total == 0
                ? "La rama no contiene recursos."
                : $"Activados {result.Succeeded} de {result.Total}.";

            if (result.HasProblems)
            {
                _dialogs.ShowCloseProblems(result.Problems);
            }
        }
        finally
        {
            branch.IsBusy = false;
        }

        await RefreshStatesAsync().ConfigureAwait(true);
    }

    /// <summary>Desactiva la rama: pregunta si minimizar o cerrar (§12).</summary>
    [RelayCommand]
    private async Task DeactivateBranchAsync(NodeViewModel? node)
    {
        var branch = node ?? SelectedNode;

        if (branch is null || !branch.IsBranch)
        {
            return;
        }

        var count = _tree.Current.DescendantsOf(branch.Id).Count(n => n.Resource is not null);

        if (count == 0)
        {
            StatusMessage = "La rama no contiene recursos.";
            return;
        }

        var choice = _dialogs.AskBranchDeactivation(branch.DisplayName, count);

        if (choice == BranchDeactivationChoice.Cancel)
        {
            return;
        }

        branch.IsBusy = true;

        try
        {
            var result = choice == BranchDeactivationChoice.MinimizeAll
                ? await _branches.MinimizeAllAsync(branch.Id).ConfigureAwait(true)
                : await _branches.CloseAllAsync(branch.Id).ConfigureAwait(true);

            StatusMessage = choice == BranchDeactivationChoice.MinimizeAll
                ? $"Minimizados {result.Succeeded}."
                : $"Cerrados {result.Succeeded} de {result.Total}.";

            if (result.HasProblems)
            {
                _dialogs.ShowCloseProblems(result.Problems);
            }
        }
        finally
        {
            branch.IsBusy = false;
        }

        await RefreshStatesAsync().ConfigureAwait(true);
    }


    // ---------------------------------------------------------- Apertura (§11, §13, §15)

    [RelayCommand]
    private async Task OpenAsync(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;

        if (target?.Resource is not { } resource)
        {
            return;
        }

        target.IsBusy = true;

        try
        {
            var options = LaunchOptions.Default;

            // «Preguntar» solo tiene sentido si de verdad hay algo abierto que traer al
            // frente; si no, se abre sin molestar al usuario con un diálogo vacío (§13).
            var behavior = resource.OpenBehavior == OpenBehavior.Ask
                ? await ResolveAskBehaviorAsync(target, resource).ConfigureAwait(true)
                : resource.OpenBehavior;

            if (behavior is null)
            {
                StatusMessage = "Apertura cancelada.";
                return;
            }

            var result = await _launcher
                .LaunchAsync(resource, options with { OpenBehavior = behavior }, CancellationToken.None)
                .ConfigureAwait(true);

            await HandleLaunchResultAsync(target, resource, result).ConfigureAwait(true);
        }
        finally
        {
            target.IsBusy = false;
        }
    }

    private async Task<OpenBehavior?> ResolveAskBehaviorAsync(NodeViewModel node, WorkspaceResource resource)
    {
        var match = await _locator.FindAsync(resource).ConfigureAwait(true);

        return match is null
            ? OpenBehavior.NewInstance
            : _dialogs.AskDuplicateBehavior(node.DisplayName);
    }

    private async Task HandleLaunchResultAsync(
        NodeViewModel node, WorkspaceResource resource, LaunchResult result)
    {
        switch (result.Outcome)
        {
            case LaunchOutcome.Launched:
                node.State = ResourceState.Opening;
                StatusMessage = $"Abriendo «{node.DisplayName}»…";
                break;

            case LaunchOutcome.BroughtToFront:
                node.State = ResourceState.Active;
                StatusMessage = $"«{node.DisplayName}» ya estaba abierto.";
                break;

            case LaunchOutcome.NotFound:
                node.State = ResourceState.NotFound;
                await HandleBrokenResourceAsync(node, resource).ConfigureAwait(true);
                break;

            case LaunchOutcome.Cancelled:
                StatusMessage = "Apertura cancelada.";
                break;

            default:
                node.State = ResourceState.Error;
                _dialogs.ShowError(
                    $"No se pudo abrir «{node.DisplayName}».\n\n{result.Message}");
                StatusMessage = "No se pudo abrir.";
                break;
        }

        if (result.Succeeded)
        {
            resource.LastOpenedAt = DateTimeOffset.Now;
            resource.LastKnownProcessId = result.ProcessId;
            resource.LastKnownWindowHandle = result.WindowHandle;
            await _tree.UpdateResourceAsync(node.Model).ConfigureAwait(true);
        }
    }

    /// <summary>Aplica la decisión del usuario sobre un recurso cuyo destino ya no existe (§15).</summary>
    private async Task HandleBrokenResourceAsync(NodeViewModel node, WorkspaceResource resource)
    {
        var isFolder = resource.ResourceType is ResourceType.Folder or ResourceType.VsCodeProject;
        var choice = _dialogs.AskAboutBrokenResource(
            node.DisplayName, resource.Path ?? resource.Url ?? "(sin ruta)", isFolder);

        switch (choice)
        {
            case BrokenResourceChoice.Locate:
                var newPath = isFolder
                    ? _dialogs.PickFolder($"Buscar la carpeta de «{node.DisplayName}»")
                    : _dialogs.PickFile($"Buscar el archivo de «{node.DisplayName}»");

                if (newPath is null)
                {
                    return;
                }

                // Se actualiza la ruta pero no el nombre: el nombre es del usuario (§7).
                resource.Path = PathNormalizer.Normalize(newPath);
                await _tree.UpdateResourceAsync(node.Model).ConfigureAwait(true);

                Rebuild();
                StatusMessage = $"Ruta actualizada para «{node.DisplayName}».";
                break;

            case BrokenResourceChoice.Remove:
                await _tree.DeleteAsync(node.Id).ConfigureAwait(true);
                Rebuild();
                StatusMessage = "Referencia eliminada del panel.";
                break;

            case BrokenResourceChoice.Keep:
                StatusMessage = "La referencia se mantiene marcada como no encontrada.";
                break;
        }
    }

}
