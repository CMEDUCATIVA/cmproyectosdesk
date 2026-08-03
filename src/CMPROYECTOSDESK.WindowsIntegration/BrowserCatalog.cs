using System.IO;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Descubre los navegadores instalados leyendo el registro (§14).
///
/// La clave <c>StartMenuInternet</c> es el sitio donde Windows lleva décadas anotando los
/// navegadores registrados, y es la única forma fiable de enumerarlos sin dar por sentado
/// qué hay instalado. Los perfiles de los navegadores Chromium se leen de su archivo
/// <c>Local State</c>, que es el que la propia interfaz del navegador utiliza.
/// </summary>
public sealed class BrowserCatalog : IBrowserCatalog
{
    private const string StartMenuInternetKey = @"SOFTWARE\Clients\StartMenuInternet";

    private readonly ILogger<BrowserCatalog> _logger;

    public BrowserCatalog(ILogger<BrowserCatalog> logger)
    {
        _logger = logger;
    }

    public IReadOnlyList<BrowserInfo> GetInstalledBrowsers()
    {
        var browsers = new List<BrowserInfo>();
        var defaultKey = GetDefaultBrowserKey();

        // Se miran las dos ramas: hay navegadores que se registran por equipo y otros solo
        // para el usuario actual.
        foreach (var root in new[] { Registry.LocalMachine, Registry.CurrentUser })
        {
            try
            {
                using var clients = root.OpenSubKey(StartMenuInternetKey);
                if (clients is null)
                {
                    continue;
                }

                foreach (var name in clients.GetSubKeyNames())
                {
                    var browser = ReadBrowser(clients, name, defaultKey);

                    if (browser is not null
                        && !browsers.Any(b => string.Equals(
                            b.ExecutablePath, browser.ExecutablePath, StringComparison.OrdinalIgnoreCase)))
                    {
                        browsers.Add(browser);
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "No se pudo leer la lista de navegadores de {Root}.", root.Name);
            }
        }

        // El predeterminado primero: es el que la mayoría querrá usar.
        return browsers
            .OrderByDescending(b => b.IsDefault)
            .ThenBy(b => b.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public IReadOnlyList<string> GetProfiles(BrowserInfo browser)
    {
        ArgumentNullException.ThrowIfNull(browser);

        if (!browser.IsChromium)
        {
            // Firefox gestiona los perfiles de otra manera y no admite --profile-directory;
            // se declara sin perfiles en lugar de ofrecer algo que no funcionaría.
            return Array.Empty<string>();
        }

        var localState = FindLocalStateFile(browser);
        if (localState is null || !File.Exists(localState))
        {
            return ["Default"];
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(localState));

            if (!document.RootElement.TryGetProperty("profile", out var profile)
                || !profile.TryGetProperty("info_cache", out var cache))
            {
                return ["Default"];
            }

            return cache.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudieron leer los perfiles de {Browser}.", browser.DisplayName);
            return ["Default"];
        }
    }

    private BrowserInfo? ReadBrowser(RegistryKey clients, string name, string? defaultKey)
    {
        try
        {
            using var browserKey = clients.OpenSubKey(name);
            using var commandKey = browserKey?.OpenSubKey(@"shell\open\command");

            if (commandKey?.GetValue(null) is not string command || command.Length == 0)
            {
                return null;
            }

            var executable = ExtractExecutable(command);
            if (executable is null || !File.Exists(executable))
            {
                return null;
            }

            var displayName = browserKey?.GetValue(null) as string ?? name;

            return new BrowserInfo
            {
                Key = name,
                DisplayName = displayName,
                ExecutablePath = executable,
                IsChromium = IsChromiumBased(executable),
                IsDefault = IsTheDefaultOne(executable, defaultKey),
            };
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Entrada de navegador ilegible: {Name}.", name);
            return null;
        }
    }

    /// <summary>
    /// Decide si este navegador es el predeterminado de Windows.
    ///
    /// Se compara **ejecutable con ejecutable**. Parece obvio y no lo era: antes se comparaba
    /// el nombre de la clave del registro —«Google Chrome»— con el ejecutable al que apunta
    /// la asociación de Windows —«chrome.exe»—, que no coinciden nunca. El resultado medido
    /// en este equipo: tres navegadores instalados y ninguno marcado como predeterminado.
    ///
    /// Y no era un detalle estético. Sin predeterminado, abrir una página se delegaba en el
    /// shell, que no admite argumentos: ni ventana propia ni incógnito, la página caía como
    /// una pestaña más en la ventana que hubiera delante. Los iconos de las páginas se
    /// quedaban en el globo genérico por lo mismo.
    /// </summary>
    private static bool IsTheDefaultOne(string executable, string? defaultExecutable) =>
        !string.IsNullOrEmpty(defaultExecutable)
        && string.Equals(
            Path.GetFileName(executable), defaultExecutable, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// El comando registrado viene con la ruta entrecomillada y a veces con argumentos
    /// detrás; aquí solo interesa el ejecutable.
    /// </summary>
    private static string? ExtractExecutable(string command)
    {
        var trimmed = command.Trim();

        if (trimmed.StartsWith('"'))
        {
            var closing = trimmed.IndexOf('"', 1);
            return closing > 1 ? trimmed[1..closing] : null;
        }

        var space = trimmed.IndexOf(' ');
        return space < 0 ? trimmed : trimmed[..space];
    }

    private static bool IsChromiumBased(string executablePath)
    {
        var file = Path.GetFileName(executablePath);

        return file.Equals("chrome.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("msedge.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("brave.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("opera.exe", StringComparison.OrdinalIgnoreCase)
            || file.Equals("vivaldi.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static string? FindLocalStateFile(BrowserInfo browser)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var file = Path.GetFileName(browser.ExecutablePath).ToLowerInvariant();

        return file switch
        {
            "chrome.exe" => Path.Combine(local, @"Google\Chrome\User Data\Local State"),
            "msedge.exe" => Path.Combine(local, @"Microsoft\Edge\User Data\Local State"),
            "brave.exe" => Path.Combine(local, @"BraveSoftware\Brave-Browser\User Data\Local State"),
            "vivaldi.exe" => Path.Combine(local, @"Vivaldi\User Data\Local State"),
            "opera.exe" => Path.Combine(roaming, @"Opera Software\Opera Stable\Local State"),
            _ => null,
        };
    }

    /// <summary>
    /// Navegador predeterminado según la asociación de protocolo del usuario, que es donde
    /// Windows guarda de verdad la elección hecha en Configuración.
    /// </summary>
    private string? GetDefaultBrowserKey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"SOFTWARE\Microsoft\Windows\Shell\Associations\UrlAssociations\https\UserChoice");

            var progId = key?.GetValue("ProgId") as string;
            if (string.IsNullOrEmpty(progId))
            {
                return null;
            }

            // El identificador de programa no es el nombre de la clave del navegador
            // —«ChromeHTML» no es «Google Chrome»—, así que se resuelve por su ejecutable,
            // que es lo único que ambas ramas del registro tienen en común.
            using var command = Registry.ClassesRoot.OpenSubKey($@"{progId}\shell\open\command");
            var executable = command?.GetValue(null) as string;

            if (executable is null)
            {
                return null;
            }

            var path = ExtractExecutable(executable);
            return path is null ? null : Path.GetFileName(path);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo determinar el navegador predeterminado.");
            return null;
        }
    }
}
