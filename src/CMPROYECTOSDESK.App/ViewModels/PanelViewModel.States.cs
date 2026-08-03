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
/// Comprobacion del estado real de cada fila contra el sistema (§10) y el margen que se le
/// concede a un programa recien lanzado hasta que tiene ventana.
/// </summary>
public partial class PanelViewModel
{
    // ---------------------------------------------------- Comprobación de estados (§10)

    /// <summary>
    /// Recalcula el estado de todo el árbol preguntando al sistema (§10). Se ejecuta fuera
    /// del hilo de interfaz porque recorre las ventanas y los procesos, y luego se vuelca
    /// de una sola vez para no repintar el panel decenas de veces (§30).
    /// </summary>
    public async Task RefreshStatesAsync()
    {
        var nodes = AllNodes.Where(n => n.Resource is not null).ToList();

        if (nodes.Count == 0)
        {
            return;
        }

        var (evaluated, snapshot) = await Task.Run(() =>
            {
                // Una sola fotografía del escritorio para toda la pasada.
                //
                // Antes cada fila hacía su propio barrido de ventanas: con veinticinco
                // recursos eran veinticinco recorridos completos, y entre uno y otro cambia
                // el orden de profundidad. Eso hacía que dos filas del mismo programa
                // resolvieran a ventanas distintas en la misma comprobación y que sus
                // iconos —minimizar, restaurar— cambiaran y volvieran a cambiar a cada
                // clic. Con una fotografía común, todas las filas deciden sobre lo mismo.
                var windows = _scanner.GetWindows();

                var results = nodes
                    .Select(n => (Node: n, Status: _states.Evaluate(n.Resource!, windows)))
                    .ToList();

                // La misma fotografía sale de aquí: fuera hace falta para saber de qué
                // ventana es cada coincidencia, y volver a pedirla sería otra distinta.
                return (Results: results, Windows: windows);
            })
            .ConfigureAwait(true);

        // Las ventanas de esta pasada, por identificador: es lo que permite pasarle a la
        // memoria de programas la ventana entera —título, proceso— y no solo su número.
        var byHandle = snapshot.ToDictionary(w => w.Handle);

        var alguienSeCerro = false;
        var convertidos = new List<string>();

        foreach (var (node, status) in evaluated)
        {
            // Un programa recién lanzado todavía no tiene ventana, así que la comprobación
            // lo da por cerrado. Mientras dure su margen se respeta el «Abriendo»: lo
            // contrario es contradecir al usuario justo después de obedecerle.
            if (status.State == ResourceState.Closed && node.IsOpeningExpected)
            {
                node.State = ResourceState.Opening;
                continue;
            }

            // Se mira lo que había antes de pisarlo: el paso de abierto a cerrado es
            // justamente el momento en que hay que guardar.
            var estabaAbierto = node.State is ResourceState.Active or ResourceState.Minimized;

            node.EndOpening();
            node.State = status.State;

            if (node.Resource is not { } resource)
            {
                continue;
            }

            // El handle aprendido se guarda en memoria como pista para la próxima búsqueda;
            // no se escribe en la base de datos en cada comprobación.
            // De una ventana que sea **esta** ventana se aprende; de una que solo se le
            // parece, no.
            //
            // La búsqueda tiene un último recurso que se conforma con que coincida el
            // programa. Sirve para pintar el estado, pero no para quedarse con nada: con
            // cinco proyectos abiertos en el mismo editor, una fila cuya ventana ya no existe
            // engancha la de otro proyecto. Antes eso duraba lo que durase la sesión; desde
            // que hay memoria en disco se quedaría grabado, y una fila acabaría abriendo el
            // proyecto de otra. Se vio pasar con estas mismas filas.
            if (status.Window is { } window && window.Confidence != MatchConfidence.Heuristic)
            {
                resource.LastKnownWindowHandle = window.WindowHandle;
                resource.LastKnownProcessId = window.ProcessId;

                // Mientras el programa vive se le aprende lo que después no se le podrá
                // preguntar: con qué está arrancado y desde dónde.
                if (byHandle.TryGetValue(window.WindowHandle, out var reference))
                {
                    _memory.Observe(resource, reference);
                }

                // Y en cuanto se sabe qué había dentro, la fila deja de ser una ventana.
                if (Promote(node, resource) is { } convertido)
                {
                    convertidos.Add(convertido);
                }
            }
            else if (estabaAbierto && _memory.NoteClosed(resource))
            {
                alguienSeCerro = true;
            }
        }

        // Lo aprendido baja a disco en cuanto se aprende, no cuando toque el reloj.
        //
        // Al principio esto solo se hacía al detectar un cierre, y dejaba una ventana mala:
        // lo observado de un programa vivo se quedaba en memoria, y si CMPROYECTOSDESK se cerraba
        // antes de la siguiente vuelta del reloj, se perdía. Escribir aquí cuesta unas pocas
        // filas y solo cuando hay algo nuevo que contar.
        if (_memory.PendingCount > 0)
        {
            var guardados = await _memory.FlushAsync().ConfigureAwait(true);

            // Del cierre sí se avisa: es el momento en que el usuario espera ver que algo se
            // ha guardado, y sin una palabra parecía que no se hacía nada.
            if (alguienSeCerro && guardados > 0)
            {
                StatusMessage = "Guardado para poder reabrirlo.";
            }
        }

        // Las ramas heredan el estado de lo que contienen, de las hojas hacia arriba.
        foreach (var branch in AllNodes.Where(n => n.IsBranch).Reverse())
        {
            var childStates = branch.Children.Select(c => c.State).ToList();
            branch.State = ResourceStateService.AggregateBranchState(childStates);
        }

        // Una fila que cambia de naturaleza cambia también de icono y de forma de abrirse,
        // así que hay que rehacerla. Va al final para no tocar el árbol mientras se recorre.
        if (convertidos.Count > 0)
        {
            Rebuild();
            await RefreshStatesAsync().ConfigureAwait(true);

            StatusMessage = convertidos.Count == 1
                ? convertidos[0]
                : $"{convertidos.Count} vínculos guardados: ya no dependen de que el programa esté abierto.";
        }
    }

    /// <summary>
    /// Convierte una ventana vinculada en un guardado, si ya se sabe qué tenía dentro.
    ///
    /// Es el paso que hace que un vínculo no se pueda perder. Mientras la fila es «una
    /// ventana», depende de que esa ventana exista: al cerrar el programa apunta a algo que
    /// ya no está. En cuanto se sabe qué documento o qué proyecto había dentro, la fila pasa
    /// a ser eso —igual que si se hubiera añadido desde el disco— y a partir de ahí sobrevive
    /// al cierre del programa, al reinicio y a lo que haga falta.
    ///
    /// Devuelve el aviso para el usuario, o <c>null</c> si no había nada que convertir. Se
    /// avisa siempre: el usuario tiene que saber que su vínculo ha cambiado de naturaleza,
    /// aunque sea para mejor.
    /// </summary>
    private string? Promote(NodeViewModel node, WorkspaceResource resource)
    {
        // El usuario puede haber dicho que no. Entonces la fila se queda siendo una ventana,
        // con lo que eso implica: al cerrar el programa, el vínculo se pierde.
        if (!_settings.Current.ConvertLinksToSaved)
        {
            return null;
        }

        if (ResourcePromotion.Plan(resource, ProbePath) is not { } plan)
        {
            return null;
        }

        ResourcePromotion.Apply(resource, plan);
        _memory.MarkPending(resource);

        _logger.LogInformation(
            "«{Name}» pasa de ventana vinculada a {Kind}: {Path}",
            node.DisplayName,
            plan.Description,
            resource.Path);

        return $"«{node.DisplayName}» guardado como {plan.Description}: se abrirá aunque cierres el programa.";
    }

    /// <summary>Qué hay en una ruta. Es lo único de la conversión que necesita mirar el disco.</summary>
    private static PathKind ProbePath(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                return PathKind.File;
            }

            return Directory.Exists(path) ? PathKind.Directory : PathKind.None;
        }
        catch
        {
            // Rutas imposibles, unidades desconectadas, permisos: no es una ruta utilizable
            // y con eso basta para seguir buscando.
            return PathKind.None;
        }
    }
}
