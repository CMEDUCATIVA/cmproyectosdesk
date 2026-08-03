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

/// <summary>Entorno comun de datos: acceso, eleccion de proyecto y lectura de modulos.</summary>
public partial class PanelViewModel
{
    /// <summary>
    /// Lo que hace pulsar la barra del entorno común de datos.
    ///
    /// Sin proyecto elegido no hay módulos que desplegar, así que el primer clic lleva al
    /// acceso: iniciar sesión si hace falta y decir con qué proyecto se trabaja. A partir
    /// de ahí la barra hace lo natural, desplegar y recoger sus módulos.
    /// </summary>
    [RelayCommand]
    private async Task ActivateEnvironmentAsync(NodeViewModel? node)
    {
        if (node is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_settings.Current.EnvironmentProject))
        {
            await ChooseEnvironmentProjectAsync().ConfigureAwait(true);
            return;
        }

        node.IsExpanded = !node.IsExpanded;
    }

    /// <summary>
    /// Entra en el entorno común de datos y elige proyecto.
    ///
    /// Es lo que hace el botón de cambio junto a la barra del entorno, y también lo que
    /// ocurre al pulsar la barra la primera vez: sin proyecto, esa rama no puede tener
    /// módulos, así que lo primero que hace falta es decir cuál es.
    ///
    /// El inicio de sesión solo aparece si no hay ninguna válida guardada; con sesión, la
    /// ventana salta directa a la lista de proyectos.
    /// </summary>
    [RelayCommand]
    private Task ChooseEnvironmentProjectAsync() =>
        RunEnvironmentAccessAsync(EnvironmentAccessMode.ChooseProject);

    /// <summary>
    /// Vuelve a leer los módulos del proyecto que ya está configurado, sin preguntar cuál.
    /// Es lo que hay que hacer cuando en CMPROYECTOSBIM se activa o se quita un módulo.
    /// </summary>
    [RelayCommand]
    private Task RebuildEnvironmentAsync() =>
        RunEnvironmentAccessAsync(EnvironmentAccessMode.RefreshModules);

    /// <summary>
    /// Abre el acceso al entorno y aplica lo que traiga: el proyecto elegido y los módulos
    /// leídos de su menú lateral.
    ///
    /// Los módulos vienen siempre de la ventana, nunca de una lista escrita aquí: es la
    /// única forma de que sean los que ese proyecto tiene activos de verdad, incluidos los
    /// propios de esta instalación.
    /// </summary>
    private async Task RunEnvironmentAccessAsync(EnvironmentAccessMode mode)
    {
        var baseUrl = _settings.Current.EnvironmentUrl;

        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            _dialogs.ShowError(
                "Falta la dirección del entorno.\n\n" +
                "Ve a Ajustes → Entorno común de datos y escribe la dirección de tu " +
                "instalación de CMPROYECTOSBIM.");

            StatusMessage = "Falta la dirección del entorno.";
            return;
        }

        var current = _settings.Current.EnvironmentProject;

        // Refrescar módulos sin proyecto no tiene sentido: se pasa a elegirlo.
        if (mode == EnvironmentAccessMode.RefreshModules && string.IsNullOrWhiteSpace(current))
        {
            mode = EnvironmentAccessMode.ChooseProject;
        }

        if (_dialogs.AskForEnvironmentProject(
                baseUrl, current, _environment.UserDataFolder, mode) is not { } result)
        {
            return;
        }

        var chosen = result.Project;

        if (!string.Equals(chosen.Identifier, current, StringComparison.OrdinalIgnoreCase))
        {
            var settings = _settings.Current;
            settings.EnvironmentProject = chosen.Identifier;
            await _settings.SaveAsync(settings).ConfigureAwait(true);

            _logger.LogInformation("Proyecto del entorno: {Project}.", chosen.Identifier);
        }

        var count = await _seeder
            .RebuildEnvironmentModulesAsync(result.Modules)
            .ConfigureAwait(true);

        Rebuild();
        await RefreshStatesAsync().ConfigureAwait(true);

        // La rama se despliega sola: acabar de elegir proyecto y no ver sus módulos daría
        // la sensación de que no ha pasado nada.
        if (AllNodes.FirstOrDefault(n => n.Id == SampleTreeSeeder.EntornoComunId) is { } root)
        {
            root.IsExpanded = true;
        }

        StatusMessage = count > 0
            ? $"{count} módulos de «{chosen.Name}» listos."
            : "No se pudo leer el menú del proyecto.";
    }

}
