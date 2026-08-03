using System.Diagnostics;
using System.IO;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Abre recursos con el shell de Windows (§11, §14, §15).
///
/// Para archivos y carpetas se usa <c>UseShellExecute</c>, que respeta las asociaciones del
/// usuario: si alguien abre los PDF con Acrobat y no con Edge, CMPROYECTOSDESK no tiene por qué
/// opinar. Solo se toma el control cuando el usuario ha pedido algo concreto —un navegador
/// determinado, un perfil, modo aplicación—, porque eso el shell no lo sabe hacer.
/// </summary>
public sealed class ShellResourceLauncher : IResourceLauncher
{
    private readonly IOpenResourceLocator _locator;
    private readonly IWindowController _windows;
    private readonly IWindowScanner _scanner;
    private readonly IBrowserCatalog _browsers;
    private readonly ILogger<ShellResourceLauncher> _logger;

    public ShellResourceLauncher(
        IOpenResourceLocator locator,
        IWindowController windows,
        IWindowScanner scanner,
        IBrowserCatalog browsers,
        ILogger<ShellResourceLauncher> logger)
    {
        _locator = locator;
        _windows = windows;
        _scanner = scanner;
        _browsers = browsers;
        _logger = logger;
    }

    public async Task<LaunchResult> LaunchAsync(
        WorkspaceResource resource,
        LaunchOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(options);

        if (!_locator.TargetExists(resource))
        {
            // §15: no se intenta abrir algo que ya no está; quien llama ofrecerá localizarlo.
            return LaunchResult.Error(
                LaunchOutcome.NotFound,
                resource.ResourceType == ResourceType.Folder
                    ? $"La carpeta ya no existe:\n{resource.Path}"
                    : $"El archivo ya no existe:\n{resource.Path}");
        }

        // Un programa que corre como administrador no acepta encargos de uno que no lo es.
        //
        // Windows lo impide de raíz, y el efecto es el peor posible: el lanzador arranca, se
        // le niega el paso, y se cierra sin decir nada. Desde fuera parece que el panel no
        // hace nada al pulsar. Comprobado con Visual Studio Code elevado de tres formas —
        // normal, pidiendo elevación y forzando ventana nueva—: ninguna abre nada.
        //
        // Así que se avisa antes de intentarlo, porque el aviso es lo único que aquí se
        // puede ofrecer de verdad.
        if (ElevatedProgramOf(resource) is { } elevado)
        {
            return LaunchResult.Error(
                LaunchOutcome.Failed,
                $"«{Path.GetFileNameWithoutExtension(elevado)}» se está ejecutando como " +
                "administrador y Windows no permite que otro programa le pida abrir nada.\n\n" +
                "Ciérralo y ábrelo sin administrador, o ejecuta CMPROYECTOSDESK como administrador.");
        }

        var behavior = options.OpenBehavior ?? resource.OpenBehavior;

        if (behavior != OpenBehavior.NewInstance)
        {
            var match = await _locator.FindAsync(resource, cancellationToken).ConfigureAwait(false);

            if (match is not null && _windows.BringToFront(match.WindowHandle))
            {
                _logger.LogInformation(
                    "«{Path}» ya estaba abierto ({Confidence}); se ha traído al frente.",
                    resource.Path ?? resource.Url,
                    match.Confidence);

                return LaunchResult.Ok(
                    LaunchOutcome.BroughtToFront, match.ProcessId, match.WindowHandle);
            }
        }

        try
        {
            return resource.ResourceType switch
            {
                ResourceType.WebPage or ResourceType.TabGroup => LaunchWebPage(resource, options),
                // Un proyecto es una carpeta con programa propio: mismo camino.
                ResourceType.Folder or ResourceType.VsCodeProject => LaunchFolder(resource),
                ResourceType.Application or ResourceType.CustomCommand
                    or ResourceType.OpenWindow => LaunchApplication(resource),
                _ => LaunchDocument(resource),
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo abrir «{Target}».", resource.Path ?? resource.Url);
            return LaunchResult.Error(LaunchOutcome.Failed, ex.Message);
        }
    }

    private LaunchResult LaunchDocument(WorkspaceResource resource)
    {
        var info = new ProcessStartInfo
        {
            FileName = resource.Path!,
            UseShellExecute = true,
        };

        // Si el usuario ha fijado una aplicación concreta para este recurso, manda esa.
        if (!string.IsNullOrWhiteSpace(resource.PreferredApplication)
            && File.Exists(resource.PreferredApplication))
        {
            info = new ProcessStartInfo
            {
                FileName = resource.PreferredApplication,
                Arguments = Quote(resource.Path!),
                UseShellExecute = true,
            };
        }

        using var process = Process.Start(info);
        return LaunchResult.Ok(LaunchOutcome.Launched, process?.Id);
    }

    /// <summary>
    /// El programa de este recurso, si está corriendo como administrador y CMPROYECTOSDESK no.
    ///
    /// Solo mira el programa **de esta fila**: que haya por ahí otra aplicación elevada no
    /// tiene nada que ver. Y si CMPROYECTOSDESK también va elevado no hay problema que avisar, porque
    /// entonces sí puede hablar con él.
    /// </summary>
    private string? ElevatedProgramOf(WorkspaceResource resource)
    {
        var program = resource.PreferredApplication ?? resource.ExecutablePath;

        if (string.IsNullOrWhiteSpace(program) || IsCurrentProcessElevated())
        {
            return null;
        }

        var name = Path.GetFileNameWithoutExtension(program);

        var elevated = _scanner.GetWindows().Any(w =>
            w.IsElevated
            && string.Equals(w.ProcessName, name, StringComparison.OrdinalIgnoreCase));

        return elevated ? program : null;
    }

    private static bool IsCurrentProcessElevated()
    {
        using var identity = System.Security.Principal.WindowsIdentity.GetCurrent();

        return new System.Security.Principal.WindowsPrincipal(identity)
            .IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    private LaunchResult LaunchFolder(WorkspaceResource resource)
    {
        // Una carpeta que tiene su programa se abre **con él**, no en el Explorador.
        //
        // Es el caso de una carpeta de trabajo vinculada desde el editor: lo que se guardó no
        // fue «esta carpeta», fue «esta carpeta abierta en esto». Abrirla en el Explorador
        // conserva la ruta y pierde justamente lo que se quería conservar.
        if (!string.IsNullOrWhiteSpace(resource.PreferredApplication)
            && File.Exists(resource.PreferredApplication))
        {
            using var conPrograma = Process.Start(new ProcessStartInfo
            {
                FileName = resource.PreferredApplication,
                Arguments = string.IsNullOrWhiteSpace(resource.Arguments)
                    ? Quote(resource.Path!)
                    : $"{resource.Arguments} {Quote(resource.Path!)}",
                UseShellExecute = true,
            });

            return LaunchResult.Ok(LaunchOutcome.Launched, conPrograma?.Id);
        }

        // Se invoca explorer.exe en vez del shell genérico para que la carpeta se abra
        // siempre en una ventana del Explorador, con independencia de las asociaciones.
        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = Quote(resource.Path!),
            UseShellExecute = true,
        });

        return LaunchResult.Ok(LaunchOutcome.Launched, process?.Id);
    }

    private LaunchResult LaunchApplication(WorkspaceResource resource)
    {
        var executable = resource.ExecutablePath ?? resource.Path!;

        // Lo que el usuario haya escrito manda. Si no ha escrito nada, se usa lo que se
        // observó del programa mientras estaba abierto: es la diferencia entre reabrir el
        // programa vacío y reabrirlo con el documento que tenía.
        var arguments = !string.IsNullOrWhiteSpace(resource.Arguments)
            ? resource.Arguments
            : CommandLineText.ArgumentsOf(resource.LastCommandLine);

        var info = new ProcessStartInfo
        {
            FileName = executable,
            Arguments = arguments,
            UseShellExecute = true,
        };

        var workingDirectory = !string.IsNullOrWhiteSpace(resource.WorkingDirectory)
            ? resource.WorkingDirectory
            : resource.LastWorkingDirectory;

        if (!string.IsNullOrWhiteSpace(workingDirectory) && Directory.Exists(workingDirectory))
        {
            info.WorkingDirectory = workingDirectory;
        }

        using var process = Process.Start(info);
        return LaunchResult.Ok(LaunchOutcome.Launched, process?.Id);
    }

    private LaunchResult LaunchWebPage(WorkspaceResource resource, LaunchOptions options)
    {
        var url = resource.Url!;


        // Sin navegador elegido se busca el predeterminado en vez de delegar en el shell.
        // El motivo es la regla del panel: cada página abre en ventana propia y nunca se
        // mete dentro de un grupo de pestañas. El shell no admite argumentos, así que
        // abriría una pestaña más en la ventana que hubiera delante.
        var browser = ResolveBrowser(resource.PreferredApplication)
                      ?? _browsers.GetInstalledBrowsers().FirstOrDefault(b => b.IsDefault);

        // Si ni siquiera hay predeterminado localizable, se delega en Windows: mejor una
        // pestaña que no abrir nada.
        if (browser is null)
        {
            using var shellProcess = Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true,
            });

            return LaunchResult.Ok(LaunchOutcome.Launched, shellProcess?.Id);
        }

        // Lo guardado en el recurso es el valor por defecto; la llamada puede forzar otro
        // comportamiento puntual sin alterar la preferencia del usuario.
        var effective = options with
        {
            AppMode = options.AppMode || resource.OpenInAppMode,
            Private = options.Private || resource.OpenInPrivateWindow,
        };

        // Un grupo abre todas sus direcciones de una vez. Chromium las reparte en pestañas de
        // la misma ventana cuando llegan juntas en la línea de comandos, que es exactamente
        // lo que se quiere: si se lanzaran una a una saldría una ventana por pestaña.
        var urls = resource.ResourceType == ResourceType.TabGroup && resource.TabUrls.Count > 0
            ? resource.TabUrls
            : [url];

        var arguments = BuildBrowserArguments(browser, resource, effective, urls);

        // Se anotan las ventanas del navegador que ya había, para poder reconocer cuál es la
        // nueva. El identificador de proceso no sirve para esto: el que se lanza aquí muere
        // enseguida y la ventana acaba perteneciendo al navegador que ya estaba corriendo.
        var processName = Path.GetFileNameWithoutExtension(browser.ExecutablePath);
        var before = BrowserWindows(processName);

        using var process = Process.Start(new ProcessStartInfo
        {
            FileName = browser.ExecutablePath,
            Arguments = arguments,
            UseShellExecute = true,
        });

        _logger.LogInformation(
            "Abiertas {Count} direcciones en {Browser}, empezando por «{Url}».",
            urls.Count,
            browser.DisplayName,
            url);

        return LaunchResult.Ok(
            LaunchOutcome.Launched, process?.Id, AdoptNewWindow(processName, before));
    }

    /// <summary>Ventanas visibles que tiene ahora mismo ese navegador.</summary>
    private HashSet<nint> BrowserWindows(string processName) =>
        [.. _scanner.GetWindows()
            .Where(w => string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
            .Select(w => w.Handle)];

    /// <summary>
    /// Espera a que aparezca la ventana recién abierta y devuelve su identificador.
    ///
    /// Sin esto, el panel abre una página y acto seguido se olvida de dónde acabó: la
    /// siguiente vez que se pulsa, no encuentra nada abierto y vuelve a abrirla. Con el
    /// identificador guardado, la fila sabe que su ventana existe, dice «Abierto» y el clic
    /// la trae al frente en vez de duplicarla.
    ///
    /// Se espera poco y a trocitos: un navegador que ya estaba corriendo tarda décimas en
    /// sacar la ventana, y uno que arranca en frío tarda segundos —pero entonces el vínculo
    /// se recupera igual en la siguiente comprobación de estado, así que no vale la pena
    /// bloquear más tiempo aquí.
    /// </summary>
    private nint? AdoptNewWindow(string processName, HashSet<nint> before)
    {
        for (var attempt = 0; attempt < 12; attempt++)
        {
            Thread.Sleep(250);

            var nueva = _scanner.GetWindows()
                .FirstOrDefault(w =>
                    !before.Contains(w.Handle)
                    && string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase));

            if (nueva is not null)
            {
                _logger.LogInformation(
                    "La ventana nueva del navegador es {Handle} («{Title}»).", nueva.Handle, nueva.Title);

                return nueva.Handle;
            }
        }

        _logger.LogDebug("No apareció ninguna ventana nueva del navegador a tiempo.");
        return null;
    }

    /// <summary>
    /// Traduce las preferencias a la línea de comandos del navegador. Los basados en
    /// Chromium comparten argumentos; Firefox tiene los suyos y no admite perfiles por
    /// línea de comandos de la misma forma, así que ahí solo se aplica lo que sí soporta.
    /// </summary>
    internal static string BuildBrowserArguments(
        BrowserInfo browser, WorkspaceResource resource, LaunchOptions options, IReadOnlyList<string> urls)
    {
        var url = urls[0];

        var parts = new List<string>();

        if (browser.IsChromium)
        {
            if (!string.IsNullOrWhiteSpace(resource.BrowserProfile))
            {
                parts.Add($"--profile-directory={Quote(resource.BrowserProfile)}");
            }

            if (options.Private)
            {
                // Edge llama «InPrivate» a lo que Chrome llama «incógnito».
                parts.Add(
                    Path.GetFileName(browser.ExecutablePath)
                        .Equals("msedge.exe", StringComparison.OrdinalIgnoreCase)
                        ? "--inprivate"
                        : "--incognito");
            }

            // Ventana propia siempre. Es la regla del panel: un vínculo es una cosa
            // individual, y sin esto Chromium añadiría la página como una pestaña más de la
            // ventana que hubiera delante, metiéndola incluso dentro de un grupo de
            // pestañas. El modo aplicación y el privado ya abren ventana aparte por su
            // cuenta, así que ahí no hace falta y se evita duplicarla.
            if (!options.AppMode && !options.Private)
            {
                parts.Add("--new-window");
            }

            // En modo aplicación la URL viaja dentro del propio argumento, y ahí solo cabe
            // una: una ventana de aplicación no tiene pestañas.
            if (options.AppMode)
            {
                parts.Add($"--app={Quote(url)}");
                return string.Join(' ', parts);
            }

            parts.AddRange(urls.Select(Quote));

            return string.Join(' ', parts);
        }

        // Firefox: el equivalente. «-private-window» ya abre una ventana nueva.
        parts.Add(options.Private ? "-private-window" : "-new-window");

        parts.AddRange(urls.Select(Quote));
        return string.Join(' ', parts);
    }

    private BrowserInfo? ResolveBrowser(string? preferredKey)
    {
        if (string.IsNullOrWhiteSpace(preferredKey))
        {
            return null;
        }

        var installed = _browsers.GetInstalledBrowsers();

        var match = installed.FirstOrDefault(b =>
            string.Equals(b.Key, preferredKey, StringComparison.OrdinalIgnoreCase));

        if (match is null)
        {
            // El navegador guardado ya no está instalado: se recurre al predeterminado en
            // lugar de fallar, y queda constancia en el registro.
            _logger.LogInformation(
                "El navegador «{Key}» ya no está instalado; se usará el predeterminado.", preferredKey);
        }

        return match;
    }

    private static string Quote(string? value) =>
        string.IsNullOrEmpty(value) ? string.Empty : $"\"{value.TrimEnd('\\')}\"";
}
