using System.IO;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.ViewModels;

/// <summary>
/// Guardar e importar el panel entero: los ajustes y el árbol con todo lo vinculado.
///
/// Sirve para tres cosas que hasta ahora no se podían hacer: llevarse el panel a otro equipo,
/// tener una copia antes de reorganizarlo a lo bruto, y recuperarlo si algo se pierde.
/// </summary>
public partial class PanelViewModel
{
    /// <summary>Guarda una copia en un archivo de texto legible.</summary>
    [RelayCommand]
    private async Task ExportAsync()
    {
        var suggested = $"cmproyectosdesk-{DateTimeOffset.Now:yyyy-MM-dd}.json";

        if (_dialogs.PickBackupToSave(suggested) is not { Length: > 0 } path)
        {
            return;
        }

        try
        {
            var backup = WorkspaceBackup.From(
                _tree.Current.All, _settings.Current, Environment.MachineName);

            await File.WriteAllTextAsync(path, backup.ToJson()).ConfigureAwait(true);

            var count = backup.Nodes.Count;
            StatusMessage = $"Guardado: {count} elementos y tus ajustes en «{Path.GetFileName(path)}».";

            _logger.LogInformation("Copia guardada en {Path} con {Count} nodos.", path, count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo guardar la copia en {Path}.", path);
            _dialogs.ShowError($"No se pudo guardar la copia.\n\n{ex.Message}");
            StatusMessage = "No se pudo guardar la copia.";
        }
    }

    /// <summary>
    /// Restaura una copia. **Reemplaza** el panel entero, así que se pregunta antes: es la
    /// única acción del programa que puede llevarse por delante el trabajo de meses.
    /// </summary>
    [RelayCommand]
    private async Task ImportAsync()
    {
        if (_dialogs.PickBackupToOpen() is not { Length: > 0 } path)
        {
            return;
        }

        WorkspaceBackup? backup;

        try
        {
            backup = WorkspaceBackup.FromJson(await File.ReadAllTextAsync(path).ConfigureAwait(true));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo leer la copia {Path}.", path);
            _dialogs.ShowError($"No se pudo leer el archivo.\n\n{ex.Message}");
            return;
        }

        if (backup is null || backup.Nodes.Count == 0)
        {
            _dialogs.ShowError(
                "Ese archivo no es una copia de CMPROYECTOSDESK, o está incompleto.\n\n" +
                "No se ha tocado nada de lo que tienes ahora.");

            return;
        }

        var actual = _tree.Current.All.Count;

        var confirmed = _dialogs.Confirm(
            $"Se va a sustituir todo el panel por la copia.\n\n" +
            $"Copia: {backup.Nodes.Count} elementos, guardada el " +
            $"{backup.ExportedAt:dd/MM/yyyy} en «{backup.Machine}».\n" +
            $"Ahora mismo tienes {actual} elementos, y se perderán.\n\n" +
            "Tus archivos y programas no se tocan: solo cambian los accesos del panel.",
            "Importar configuración y pestañas");

        if (!confirmed)
        {
            StatusMessage = "Importación cancelada.";
            return;
        }

        try
        {
            await _tree.ReplaceAllAsync(backup.Nodes).ConfigureAwait(true);

            if (backup.Settings is { } settings)
            {
                await _settings.SaveAsync(settings).ConfigureAwait(true);
            }

            Rebuild();
            await RefreshStatesAsync().ConfigureAwait(true);

            StatusMessage = $"Importado: {backup.Nodes.Count} elementos.";
            _logger.LogInformation("Copia importada desde {Path}.", path);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo importar la copia {Path}.", path);
            _dialogs.ShowError($"No se pudo importar la copia.\n\n{ex.Message}");
        }
    }
}
