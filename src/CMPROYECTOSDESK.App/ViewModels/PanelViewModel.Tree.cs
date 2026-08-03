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
/// Operaciones sobre el arbol en si: renombrar, quitar del panel, desplegar y recoger, y
/// las acciones de contexto que llevan al Explorador o al portapapeles.
/// </summary>
public partial class PanelViewModel
{
    /// <summary>Abre la carpeta contenedora y deja el elemento seleccionado (§19).</summary>
    [RelayCommand]
    private void ShowInExplorer(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;

        if (target?.Resource?.Path is not { Length: > 0 } path)
        {
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"/select,\"{path}\"",
                UseShellExecute = true,
            })?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo mostrar «{Path}» en el Explorador.", path);
        }
    }

    [RelayCommand]
    private void CopyTarget(NodeViewModel? node)
    {
        var target = (node ?? SelectedNode)?.Target;

        if (string.IsNullOrEmpty(target))
        {
            return;
        }

        try
        {
            Clipboard.SetText(target);
            StatusMessage = "Copiado al portapapeles.";
        }
        catch (Exception ex)
        {
            // El portapapeles lo puede tener bloqueado otra aplicación; no es motivo de error.
            _logger.LogDebug(ex, "El portapapeles no estaba disponible.");
        }
    }

    [RelayCommand]
    private void BeginRename(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;

        if (target is null || !target.CanRename)
        {
            return;
        }

        target.IsEditing = true;
    }

    /// <summary>Confirma la edición del nombre y la guarda (§7).</summary>
    public async Task CommitRenameAsync(NodeViewModel node, string newName)
    {
        ArgumentNullException.ThrowIfNull(node);

        node.IsEditing = false;

        var trimmed = newName?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed == node.Model.CustomName)
        {
            // Sin cambio real: se restaura lo que había para que la caja no quede vacía.
            node.DisplayName = node.Model.CustomName;
            return;
        }

        await _tree.RenameAsync(node.Id, trimmed).ConfigureAwait(true);
        Rebuild();
        StatusMessage = $"Renombrado a «{trimmed}».";
    }

    [RelayCommand]
    private async Task DeleteAsync(NodeViewModel? node)
    {
        var target = node ?? SelectedNode;
        if (target is null)
        {
            return;
        }

        // Las columnas del tablero no se quitan: se dice por qué en vez de no hacer nada.
        if (target.IsProtected)
        {
            StatusMessage = "Las columnas del tablero no se pueden quitar; sí renombrar y reordenar.";
            _dialogs.ShowError(
                $"«{target.DisplayName}» es una columna fija del tablero y no se puede quitar.\n\n" +
                "Sí puedes renombrarla, cambiarla de sitio entre las demás columnas y vaciar su contenido.");
            return;
        }

        var descendants = _tree.Current.DescendantsOf(target.Id).Count();

        // El diálogo va por DialogService y no por un cuadro de mensaje suelto: el panel es
        // una ventana siempre visible, y un cuadro sin dueño aparecía por detrás. El usuario
        // pulsaba eliminar y no pasaba nada.
        if (!_dialogs.ConfirmDetach(target.DisplayName, descendants, target.Target))
        {
            StatusMessage = "No se ha quitado nada.";
            return;
        }

        if (!await _tree.DeleteAsync(target.Id).ConfigureAwait(true))
        {
            StatusMessage = "No se pudo quitar.";
            return;
        }

        Rebuild();
        await RefreshStatesAsync().ConfigureAwait(true);
        StatusMessage = $"«{target.DisplayName}» quitado del panel. Sus archivos siguen en su sitio.";
    }

    [RelayCommand]
    private async Task ExpandAllAsync() => await SetExpansionAsync(true).ConfigureAwait(true);

    [RelayCommand]
    private async Task CollapseAllAsync() => await SetExpansionAsync(false).ConfigureAwait(true);

    private async Task SetExpansionAsync(bool expanded)
    {
        foreach (var node in AllNodes.Where(n => n.IsBranch))
        {
            node.IsExpanded = expanded;
            await _tree.SetExpandedAsync(node.Id, expanded).ConfigureAwait(true);
        }

        StatusMessage = expanded ? "Todas las ramas desplegadas." : "Todas las ramas contraídas.";
    }

    /// <summary>Guarda el estado de una rama al desplegarla o contraerla (§9).</summary>
    public Task SetExpandedAsync(NodeViewModel node, bool expanded)
    {
        ArgumentNullException.ThrowIfNull(node);
        return _tree.SetExpandedAsync(node.Id, expanded);
    }

    // -------------------------------------------------------------- Drag and drop

    /// <summary>
    /// Comprueba un destino sin ejecutar nada. Se llama en cada movimiento del arrastre,
    /// así que solo hace cálculo en memoria (§8).
    /// </summary>
    public MovePlan PlanMove(Guid movingId, Guid? newParentId, int insertIndex) =>
        _tree.PlanMove(movingId, newParentId, insertIndex);

    /// <summary>Ejecuta el movimiento y lo guarda de inmediato (§8).</summary>
    public async Task<MovePlan> MoveAsync(Guid movingId, Guid? newParentId, int insertIndex)
    {
        var plan = await _tree.MoveAsync(movingId, newParentId, insertIndex).ConfigureAwait(true);

        if (plan.IsValid)
        {
            if (!plan.IsNoOp)
            {
                Rebuild();
                StatusMessage = "Movido.";

                // Rehacer el árbol crea filas nuevas, y una fila nace diciendo «Cerrado»:
                // lo único que se sabe de ella sin mirar el sistema es si su destino existe.
                // Sin esta comprobación, mover algo dejaba el panel entero en «Cerrado»
                // aunque hubiera media docena de ventanas abiertas delante.
                await RefreshStatesAsync().ConfigureAwait(true);
            }
        }
        else
        {
            StatusMessage = plan.Reason ?? "No se puede mover ahí.";
            _logger.LogDebug("Arrastre rechazado: {Reason}", plan.Reason);
        }

        return plan;
    }

}
