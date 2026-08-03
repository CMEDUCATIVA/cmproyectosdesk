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
/// Dar de alta cosas en el panel: ramas, archivos, carpetas, aplicaciones y paginas.
///
/// Aqui vive tambien la regla de donde cae lo que se anade: suelto en el nivel principal
/// y el primero, nunca dentro de lo que estuviera seleccionado.
/// </summary>
public partial class PanelViewModel
{
    // ------------------------------------------------------------------- Comandos

    [RelayCommand]
    private async Task AddRootBranchAsync()
    {
        var node = await _tree.CreateBranchAsync(null, "Nueva rama").ConfigureAwait(true);

        if (node is null)
        {
            return;
        }

        Rebuild();
        BeginEditing(node.Id);
        StatusMessage = "Rama creada. Escribe su nombre y pulsa Entrar.";
    }

    [RelayCommand]
    private async Task AddChildBranchAsync(NodeViewModel? parent)
    {
        var target = parent ?? SelectedNode;

        // Si lo seleccionado es una hoja, la subrama se crea junto a ella, no dentro:
        // un recurso no puede contener nada (§5).
        var parentId = target is null ? null
            : target.IsBranch ? target.Id
            : target.ParentId;

        // Las columnas del tablero solo guardan recursos.
        if (parentId is { } candidato && _tree.Current.Find(candidato) is { IsProtected: true } columna)
        {
            StatusMessage = $"«{columna.CustomName}» es una columna del tablero: solo admite recursos.";
            return;
        }

        var node = await _tree.CreateBranchAsync(parentId, "Nueva rama").ConfigureAwait(true);

        if (node is null)
        {
            StatusMessage = "No se pudo crear la rama ahí.";
            return;
        }

        if (parentId is { } id)
        {
            await _tree.SetExpandedAsync(id, true).ConfigureAwait(true);
        }

        Rebuild();
        BeginEditing(node.Id);
        StatusMessage = "Subrama creada.";
    }


    // ------------------------------------------------------- Alta de recursos (§6)
    //
    // Todo lo que se añade desde un menú cae suelto en el nivel principal y arriba del
    // todo. El parámetro de destino se mantiene por compatibilidad con los enlaces del
    // XAML, pero ya no decide dónde va: elegir «Archivo…» en un menú no es señalar una
    // rama, y meterlo dentro de lo seleccionado hacía desaparecer lo recién añadido.

    [RelayCommand]
    private async Task AddFileAsync(NodeViewModel? target)
    {
        if (_dialogs.PickFile() is not { } path)
        {
            return;
        }

        await AddLoosePathAsync(path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task AddFolderAsync(NodeViewModel? target)
    {
        if (_dialogs.PickFolder() is not { } path)
        {
            return;
        }

        await AddLoosePathAsync(path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task AddApplicationAsync(NodeViewModel? target)
    {
        if (_dialogs.PickApplication() is not { } path)
        {
            return;
        }

        await AddLoosePathAsync(path).ConfigureAwait(true);
    }

    [RelayCommand]
    private async Task AddWebPageAsync(NodeViewModel? target)
    {
        if (_dialogs.AskForWebPage() is not { } result)
        {
            return;
        }

        await AddLooseResourceAsync(result.Resource, result.Name).ConfigureAwait(true);
    }

    /// <summary>
    /// Añade rutas soltadas desde el Explorador. Acepta varias de golpe, que es lo natural
    /// cuando se arrastra una selección múltiple.
    /// </summary>
    public async Task AddDroppedPathsAsync(IEnumerable<string> paths, NodeViewModel? target)
    {
        ArgumentNullException.ThrowIfNull(paths);

        var added = 0;

        foreach (var path in paths)
        {
            if (await AddPathAsync(path, target).ConfigureAwait(true))
            {
                added++;
            }
        }

        StatusMessage = added switch
        {
            0 => "No se ha añadido nada.",
            1 => "Añadido 1 elemento.",
            _ => $"Añadidos {added} elementos.",
        };
    }

    /// <summary>
    /// Da de alta una dirección soltada desde el navegador (§14). El título viene del
    /// propio navegador cuando lo entrega; si no, se usa el dominio como nombre inicial.
    /// </summary>
    public async Task AddDroppedUrlAsync(string url, string? title, NodeViewModel? target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(url);

        try
        {
            var resource = ResourceFactory.FromUrl(url);
            var name = string.IsNullOrWhiteSpace(title)
                ? ResourceFactory.SuggestName(resource)
                : title.Trim();

            await AddResourceAsync(resource, name, target).ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo añadir la dirección «{Url}».", url);
            _dialogs.ShowError($"No se pudo añadir la dirección:\n{url}\n\n{ex.Message}");
        }
    }

    private async Task<bool> AddPathAsync(string path, NodeViewModel? target)
    {
        if (BuildPathResource(path) is not { } built)
        {
            return false;
        }

        await AddResourceAsync(built.Resource, built.Name, target).ConfigureAwait(true);
        return true;
    }

    /// <summary>Alta de una ruta desde el menú: suelta y arriba, no dentro de la selección.</summary>
    private async Task AddLoosePathAsync(string path)
    {
        if (BuildPathResource(path) is { } built)
        {
            await AddLooseResourceAsync(built.Resource, built.Name).ConfigureAwait(true);
        }
    }

    private (WorkspaceResource Resource, string Name)? BuildPathResource(string path)
    {
        try
        {
            var isDirectory = Directory.Exists(path);

            if (!isDirectory && !File.Exists(path))
            {
                _dialogs.ShowError($"No se encuentra:\n{path}");
                return null;
            }

            // Una carpeta con solución, proyecto o package.json se marca como proyecto de
            // código para que su icono y su comportamiento lo reflejen (§6).
            var isCodeProject = isDirectory && LooksLikeCodeProject(path);
            var resource = ResourceFactory.FromPath(path, isDirectory, isCodeProject);

            return (resource, ResourceFactory.SuggestName(resource));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo añadir «{Path}».", path);
            _dialogs.ShowError($"No se pudo añadir:\n{path}\n\n{ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Alta desde el menú: el recurso queda suelto en el nivel principal y el primero.
    ///
    /// No entra en lo que estuviera seleccionado. Antes sí, y confundía: se añadía un
    /// archivo y desaparecía dentro de una rama cerrada, sin que quedara claro por qué. El
    /// arrastre sí respeta el destino, porque ahí el usuario ha señalado dónde quiere que
    /// caiga; elegir «Archivo…» en un menú no señala nada.
    /// </summary>
    private async Task AddLooseResourceAsync(WorkspaceResource resource, string name)
    {
        var node = await _tree.CreateLooseResourceAsync(name, resource).ConfigureAwait(true);

        Rebuild();
        SelectNode(node.Id);

        StatusMessage = $"«{name}» añadido arriba. Arrástralo a la rama que quieras.";
    }

    private async Task AddResourceAsync(WorkspaceResource resource, string name, NodeViewModel? target)
    {
        // Si lo seleccionado es una hoja, el recurso entra junto a ella y no dentro: un
        // recurso no puede contener otro (§5).
        var parentId = target is null ? null
            : target.IsBranch ? target.Id
            : target.ParentId;

        var node = await _tree.CreateResourceAsync(parentId, name, resource).ConfigureAwait(true);

        if (parentId is { } id)
        {
            await _tree.SetExpandedAsync(id, true).ConfigureAwait(true);
        }

        Rebuild();
        SelectNode(node.Id);
        StatusMessage = $"Añadido «{name}».";
    }

    private static bool LooksLikeCodeProject(string directory)
    {
        try
        {
            return ResourceFactory.LooksLikeCodeProject(
                Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName)!);
        }
        catch
        {
            // Una carpeta sin permisos de lectura simplemente no se clasifica como proyecto.
            return false;
        }
    }

    /// <summary>Vincula una ventana ya abierta eligiéndola de una lista (§16).</summary>
    [RelayCommand]
    private async Task AddOpenWindowAsync(NodeViewModel? target)
    {
        if (_dialogs.AskForOpenWindow(_scanner, _icons) is not { } result)
        {
            return;
        }

        await AddLooseResourceAsync(result.Resource, result.Name).ConfigureAwait(true);
        await RefreshStatesAsync().ConfigureAwait(true);
    }

}
