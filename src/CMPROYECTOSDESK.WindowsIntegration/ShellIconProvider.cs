using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Extrae del shell el icono real de un archivo, carpeta o programa (§6, §15).
///
/// Los iconos se piden con <c>SHGFI_USEFILEATTRIBUTES</c>, así que también hay icono para
/// rutas que ya no existen: un recurso roto sigue mostrando el icono de su tipo en vez de
/// quedarse en blanco. El resultado se guarda en caché por extensión —o por ruta, en el
/// caso de los ejecutables, que llevan icono propio— porque el árbol vuelve a pedirlos
/// cada vez que se reconstruye.
/// </summary>
public sealed class ShellIconProvider
{
    private readonly ConcurrentDictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);
    private readonly IBrowserCatalog _browsers;
    private readonly ILogger<ShellIconProvider> _logger;

    public ShellIconProvider(IBrowserCatalog browsers, ILogger<ShellIconProvider> logger)
    {
        _browsers = browsers;
        _logger = logger;
    }

    /// <summary>Icono del recurso, o <c>null</c> si no procede usar uno del sistema.</summary>
    public ImageSource? GetIcon(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (resource.ResourceType is ResourceType.WebPage or ResourceType.TabGroup)
        {
            // Una dirección no tiene icono en el shell, y el globo genérico que se ponía en
            // su lugar dejaba media lista con el mismo dibujo. El icono del navegador que la
            // va a abrir sí dice algo: de un vistazo se ve que eso es una página y en qué
            // navegador se abrirá.
            //
            // Las privadas se quedan sin icono a propósito: la interfaz les pone su propio
            // símbolo, que es lo que avisa de que esa página se abrirá sin sesión.
            return resource.OpenInPrivateWindow ? null : BrowserIcon(resource);
        }

        if (string.IsNullOrWhiteSpace(resource.Path))
        {
            return null;
        }

        var isDirectory = resource.ResourceType is ResourceType.Folder or ResourceType.VsCodeProject;
        return GetIcon(resource.Path, isDirectory);
    }

    /// <summary>
    /// Icono del navegador con el que se abrirá la página: el elegido en el recurso, y si no
    /// hay ninguno, el predeterminado de Windows.
    /// </summary>
    private ImageSource? BrowserIcon(WorkspaceResource resource)
    {
        var installed = _browsers.GetInstalledBrowsers();

        var browser = installed.FirstOrDefault(b =>
                          string.Equals(
                              b.Key,
                              resource.PreferredApplication,
                              StringComparison.OrdinalIgnoreCase))
                      ?? installed.FirstOrDefault(b => b.IsDefault);

        return browser is null ? null : GetIcon(browser.ExecutablePath, false);
    }

    public ImageSource? GetIcon(string path, bool isDirectory)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        // Los ejecutables y accesos directos tienen icono propio, así que la caché va por
        // ruta completa. El resto comparte icono por extensión.
        var extension = System.IO.Path.GetExtension(path);
        var hasOwnIcon = extension.Equals(".exe", StringComparison.OrdinalIgnoreCase)
                         || extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                         || extension.Equals(".ico", StringComparison.OrdinalIgnoreCase);

        var key = isDirectory ? "<carpeta>" : hasOwnIcon ? path : extension;

        return _cache.GetOrAdd(key, _ => Load(path, isDirectory));
    }

    private ImageSource? Load(string path, bool isDirectory)
    {
        var info = new SHFILEINFO { szDisplayName = string.Empty, szTypeName = string.Empty };
        var flags = (uint)(ShellFileInfoFlags.Icon | ShellFileInfoFlags.SmallIcon
                           | ShellFileInfoFlags.UseFileAttributes);

        var attributes = isDirectory ? FileAttributes.Directory : FileAttributes.Normal;

        var result = NativeMethods.SHGetFileInfo(
            path, attributes, ref info, (uint)Marshal.SizeOf<SHFILEINFO>(), flags);

        if (result == nint.Zero || info.hIcon == nint.Zero)
        {
            _logger.LogDebug("El shell no devolvió icono para «{Path}».", path);
            return null;
        }

        try
        {
            var source = Imaging.CreateBitmapSourceFromHIcon(
                info.hIcon,
                System.Windows.Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());

            // Congelar permite compartir la imagen entre hilos y evita que WPF la siga
            // vigilando: estos iconos no cambian.
            source.Freeze();
            return source;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo convertir el icono de «{Path}».", path);
            return null;
        }
        finally
        {
            // El icono lo crea el shell y es responsabilidad de quien lo pide destruirlo;
            // sin esto se filtrarían objetos GDI en cada recarga del árbol.
            NativeMethods.DestroyIcon(info.hIcon);
        }
    }
}
