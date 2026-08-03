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
/// Vincular una ventana senalandola con el raton (§16), y decidir que se vincula de ella:
/// la carpeta del Explorador, la pagina que se ve o la ventana entera con sus pestanas.
/// </summary>
public partial class PanelViewModel
{
    /// <summary>
    /// Vincula una ventana señalándola con el ratón (§16).
    ///
    /// Windows no permite arrastrar una ventana hasta el panel, así que el gesto va al
    /// revés: se sale del panel y se señala la ventana. Mientras dura, un marco resalta la
    /// que hay bajo el cursor; se elige pulsando encima y se cancela con Escape o con el
    /// botón derecho.
    /// </summary>
    [RelayCommand]
    private async Task PickWindowAsync()
    {
        // Pulsar el botón dos veces cancela, que es lo que espera cualquiera al ver que ha
        // entrado en un modo por error.
        if (_picker.IsPicking)
        {
            _picker.Cancel();
            return;
        }

        IsPickingWindow = true;
        StatusMessage = "Señala una ventana y pulsa. Escape o botón derecho para cancelar.";

        WindowReference? chosen;

        try
        {
            chosen = await _dialogs
                .PickWindowAsync(_picker, _effects, AccentColor())
                .ConfigureAwait(true);
        }
        finally
        {
            IsPickingWindow = false;
        }

        if (chosen is null)
        {
            StatusMessage = "No se ha vinculado ninguna ventana.";
            return;
        }

        // Se vincula lo que la ventana contiene, no la ventana, siempre que se pueda saber:
        // la carpeta del Explorador o la página del navegador sobreviven al reinicio; una
        // ventana concreta, no.
        var content = _content.Resolve(chosen);

        switch (content)
        {
            case { Kind: PickedContentKind.Folder, Target: { Length: > 0 } folder }:
                await AddLoosePathAsync(folder).ConfigureAwait(true);
                break;

            case { Kind: PickedContentKind.WebPage, Target: { Length: > 0 } url }:
                await LinkBrowserWindowAsync(chosen, content, url).ConfigureAwait(true);
                break;

            default:
                // Antes de vincular una ventana se pregunta —una sola vez— qué hacer con
                // ella cuando el programa se cierre.
                await AskAboutSavingLinksAsync().ConfigureAwait(true);

                await AddLooseResourceAsync(
                        ResourceFactory.FromWindow(chosen),
                        ResourceFactory.SuggestWindowName(chosen))
                    .ConfigureAwait(true);
                break;
        }

        await RefreshStatesAsync().ConfigureAwait(true);

        if (content.Kind == PickedContentKind.Window && chosen.IsElevated)
        {
            StatusMessage = $"«{chosen.Title}» vinculada, pero se ejecuta como administrador " +
                            "y Windows no deja controlarla desde aquí.";
        }
    }

    /// <summary>
    /// Vincula una ventana de navegador: la pestaña que se ve o la ventana entera.
    ///
    /// La pregunta solo aparece si hay más de una pestaña. Y si al final no se pudo leer
    /// ninguna dirección del grupo —el navegador tardó demasiado, o cambió de sitio la barra
    /// en una versión nueva— se guarda la página actual en vez de dejar al usuario sin nada:
    /// ha señalado una ventana y espera un vínculo, no una disculpa.
    /// </summary>
    private async Task LinkBrowserWindowAsync(
        WindowReference chosen, PickedContent content, string url)
    {
        var name = ResourceFactory.SuggestWindowName(chosen);

        var scope = content.TabCount > 1
            ? _dialogs.AskTabScope(content.TabCount, _content.MaxTabsPerGroup)
            : TabScopeChoice.CurrentPage;

        if (scope == TabScopeChoice.Cancel)
        {
            StatusMessage = "No se ha vinculado nada.";
            return;
        }

        if (scope == TabScopeChoice.WholeGroup)
        {
            StatusMessage = $"Leyendo las {content.TabCount} pestañas…";

            var urls = await Task.Run(() => _content.ReadAllTabs(chosen)).ConfigureAwait(true);

            if (urls.Count > 1)
            {
                await AddLooseResourceAsync(
                        Remember(
                            ResourceFactory.FromTabGroup(urls, privateWindow: content.IsPrivate),
                            chosen),
                        name)
                    .ConfigureAwait(true);

                StatusMessage = $"Grupo vinculado con {urls.Count} pestañas.";
                return;
            }

            StatusMessage = "No se pudieron leer las pestañas; se vincula la página actual.";
        }

        // La página **no** se ata a la ventana de la que sale. Es lo que la hace
        // independiente: al pulsarla se abre en ventana propia, no se va a buscar la pestaña
        // que tenías entre otras cuarenta. A partir de ahí, la ventana que el panel abra sí
        // es suya, y el clic la minimiza y la restaura como cualquier otra fila.
        await AddLooseResourceAsync(
                ResourceFactory.FromUrl(url, privateWindow: content.IsPrivate),
                name)
            .ConfigureAwait(true);

        if (content.IsPrivate)
        {
            StatusMessage = "Vinculada en modo incógnito: se reabrirá sin sesión.";
        }
    }

    /// <summary>
    /// Pregunta, la primera vez que se vincula una ventana, si los vínculos deben guardarse
    /// solos.
    ///
    /// Se pregunta una vez y no cada vez porque es una forma de trabajar, no una decisión
    /// por elemento: o quieres que tus vínculos sobrevivan al cierre de los programas o no.
    /// Y se pregunta —en vez de hacerlo callando— porque cambia lo que la fila **es**: deja
    /// de señalar una ventana y pasa a señalar un archivo o una carpeta del disco. Eso el
    /// usuario tiene que saberlo. Después se puede cambiar en Ajustes.
    /// </summary>
    private async Task AskAboutSavingLinksAsync()
    {
        if (_settings.Current.ConvertLinksAsked)
        {
            return;
        }

        var quiere = _dialogs.Confirm(
            "Cuando vinculas la ventana de un programa, el vínculo depende de que esa ventana " +
            "exista: al cerrar el programa se pierde.\n\n" +
            "CMPROYECTOSDESK puede guardarlo solo. Mientras el programa está abierto, mira qué tiene " +
            "dentro —el documento, la carpeta del proyecto— y deja la fila apuntando a esa " +
            "ruta. A partir de ahí el vínculo ya no se pierde: cierres el programa o reinicies, " +
            "al pulsarlo se abre con su programa y lo que tenía dentro.\n\n" +
            "¿Quieres que se guarden solos?\n\n" +
            "Se guarda la ruta, nunca el contenido, y siempre sobre la misma ficha. " +
            "Puedes cambiarlo en Ajustes.",
            "Guardado automático de los vínculos");

        var actualizados = _settings.Current;
        actualizados.ConvertLinksToSaved = quiere;
        actualizados.ConvertLinksAsked = true;

        await _settings.SaveAsync(actualizados).ConfigureAwait(true);

        StatusMessage = quiere
            ? "Los vínculos se guardarán solos."
            : "Los vínculos se quedan atados a su ventana.";
    }

    /// <summary>
    /// Le apunta al recurso en qué ventana estaba, para poder volver a ella.
    ///
    /// Solo lo usan los grupos, porque un grupo **es** una ventana: mientras viva, la fila la
    /// reconoce, dice «Abierto» y el clic la trae al frente. Una página suelta no se ata a
    /// ninguna ventana ajena a propósito —vive en una pestaña entre otras cuarenta—, y por
    /// eso al pulsarla se abre la suya.
    /// </summary>
    private static WorkspaceResource Remember(WorkspaceResource resource, WindowReference window)
    {
        resource.LastKnownWindowHandle = window.Handle;
        resource.LastKnownProcessId = window.ProcessId;
        resource.LastKnownProcessName = window.ProcessName;
        resource.LastKnownWindowTitle = window.Title;

        return resource;
    }

    /// <summary>
    /// Color de énfasis vigente, para que el resaltado siga a la personalización del panel
    /// en vez de llevar un color fijo que puede chocar con el resto.
    /// </summary>
    private static System.Windows.Media.Color AccentColor() =>
        System.Windows.Application.Current?.Resources["CMPROYECTOSDESK.Accent"] is
            System.Windows.Media.SolidColorBrush brush
            ? brush.Color
            : System.Windows.Media.Color.FromRgb(0xFF, 0x7A, 0x1F);
}
