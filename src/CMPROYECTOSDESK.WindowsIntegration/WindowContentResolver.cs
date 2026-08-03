using System.IO;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Averigua qué contiene la ventana señalada, para vincular eso en vez de la ventana.
///
/// Tres caminos, cada uno con la fiabilidad que tiene:
///
/// • **Explorador → la carpeta.** Exacto. Se le pregunta al propio shell por COM, que sabe
///   qué carpeta muestra cada una de sus ventanas.
/// • **Navegador → la página.** Mejor esfuerzo. Se lee la barra de direcciones por
///   automatización de interfaz. Es lo que hay: los navegadores no publican su dirección
///   de ninguna otra forma sin instalar una extensión.
/// • **Cualquier otra cosa → la ventana.** Word, VS Code, una terminal: su trabajo no vive
///   en una dirección, así que se guarda la ventana y se reconoce por su título.
///
/// Si algo falla, se cae al último caso. Nunca se deja al usuario sin vínculo.
///
/// Esta clase decide **cuál** de los tres caminos toca; el trabajo sucio de cada uno vive
/// aparte, en <see cref="ExplorerFolderReader"/> y <see cref="BrowserTabReader"/>. Antes
/// estaba todo aquí y el archivo pasaba de las seiscientas líneas: COM, automatización de
/// interfaz, recorridos de árbol y decisiones mezclados.
/// </summary>
public sealed class WindowContentResolver : IWindowContentResolver
{
    /// <summary>Clases de las ventanas de carpeta del Explorador.</summary>
    private static readonly HashSet<string> ExplorerClasses = new(StringComparer.Ordinal)
    {
        "CabinetWClass",   // ventana normal de carpeta
        "ExploreWClass",   // vista con panel de árbol
    };

    private readonly IBrowserCatalog _browsers;
    private readonly ExplorerFolderReader _folders;
    private readonly BrowserTabReader _tabs;
    private readonly ILogger<WindowContentResolver> _logger;

    public WindowContentResolver(
        IBrowserCatalog browsers,
        ExplorerFolderReader folders,
        BrowserTabReader tabs,
        ILogger<WindowContentResolver> logger)
    {
        _browsers = browsers;
        _folders = folders;
        _tabs = tabs;
        _logger = logger;
    }

    public int MaxTabsPerGroup => BrowserTabReader.MaxTabs;

    public PickedContent Resolve(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        try
        {
            if (ExplorerClasses.Contains(window.ClassName)
                && _folders.FolderOf(window.Handle) is { Length: > 0 } folder)
            {
                _logger.LogInformation("La ventana señalada es la carpeta «{Folder}».", folder);
                return new PickedContent(PickedContentKind.Folder, folder);
            }

            if (IsBrowser(window) && _tabs.AddressBarOf(window.Handle) is { Length: > 0 } url)
            {
                var privado = _tabs.IsPrivateWindow(window);
                var pestanas = _tabs.CountTabs(window.Handle);

                _logger.LogInformation(
                    "La ventana señalada muestra «{Url}»{Modo} y tiene {Tabs} pestañas.",
                    url,
                    privado ? " en modo privado" : string.Empty,
                    pestanas);

                return new PickedContent(PickedContentKind.WebPage, url, privado, pestanas);
            }
        }
        catch (Exception ex)
        {
            // Que no se pueda averiguar el contenido no es un error para el usuario: se
            // vincula la ventana, que es lo que hacía antes.
            _logger.LogDebug(ex, "No se pudo averiguar el contenido de la ventana señalada.");
        }

        return new PickedContent(PickedContentKind.Window, null);
    }

    public IReadOnlyList<string> ReadAllTabs(WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(window);

        return _tabs.ReadAllTabs(window);
    }

    private bool IsBrowser(WindowReference window)
    {
        if (string.IsNullOrWhiteSpace(window.ProcessName))
        {
            return false;
        }

        return _browsers.GetInstalledBrowsers().Any(browser =>
            string.Equals(
                Path.GetFileNameWithoutExtension(browser.ExecutablePath),
                window.ProcessName,
                StringComparison.OrdinalIgnoreCase));
    }
}
