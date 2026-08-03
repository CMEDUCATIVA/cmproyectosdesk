using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Web.WebView2.Core;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.Application.Services;
using Wpf.Ui.Controls;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>Qué se viene a hacer a esta ventana.</summary>
public enum EnvironmentAccessMode
{
    /// <summary>Elegir proyecto y leer sus módulos.</summary>
    ChooseProject,

    /// <summary>Volver a leer los módulos del proyecto que ya está configurado.</summary>
    RefreshModules,
}

/// <summary>
/// Acceso al entorno común de datos: iniciar sesión, elegir proyecto y leer sus módulos.
///
/// Son tres pasos encadenados en una sola ventana porque en la práctica son uno solo —«dime
/// con qué proyecto trabajas»— y separarlos obligaría a abrir tres ventanas seguidas.
///
/// El primer paso es un navegador incrustado apuntando al entorno. CMPROYECTOSDESK no ve las
/// credenciales del entorno: el usuario las escribe en la página del propio entorno,
/// exactamente igual que en su navegador de siempre, y lo único que queda aquí es la cookie
/// de sesión dentro de la carpeta de datos de la aplicación.
///
/// El segundo pregunta a la API por los proyectos de ese usuario, desde dentro del propio
/// navegador para que la petición viaje con la sesión recién iniciada.
///
/// El tercero abre el proyecto elegido y **lee su menú lateral**. Es la única forma de saber
/// qué módulos tiene activos: la API no lo publica, y esta instalación tiene módulos propios
/// que no existen en OpenProject original.
/// </summary>
public partial class EnvironmentAccessWindow : Window
{
    /// <summary>
    /// Duración que se le da a la sesión al guardarla. La cookie del entorno es de sesión
    /// —muere al cerrarse el navegador—, y aquí el navegador es una ventana que se abre y
    /// se cierra: sin esto habría que iniciar sesión cada vez, que es justo lo contrario de
    /// lo que se pide.
    /// </summary>
    private const int SessionDays = 30;

    private readonly string _baseUrl;
    private readonly string? _currentProject;
    private readonly string _userDataFolder;
    private readonly EnvironmentAccessMode _mode;
    private readonly ServerCredentialStore _credentials;

    private readonly List<EnvironmentProject> _projects = [];

    private int _page;
    private int _expectedTotal;
    private int _serverAuthAttempts;
    private bool _signedIn;
    private bool _awaitingSidebar;
    private bool _closing;

    public EnvironmentAccessWindow(
        string baseUrl,
        string? currentProject,
        string userDataFolder,
        EnvironmentAccessMode mode,
        ServerCredentialStore credentials)
    {
        _baseUrl = baseUrl;
        _currentProject = currentProject;
        _userDataFolder = userDataFolder;
        _mode = mode;
        _credentials = credentials;

        InitializeComponent();

        Loaded += OnLoaded;
        Closed += OnClosed;

        ProjectList.SelectionChanged += (_, _) =>
            AcceptButton.IsEnabled = ProjectList.SelectedItem is EnvironmentProject;
    }

    /// <summary>Proyecto elegido, o <c>null</c> si se canceló.</summary>
    public EnvironmentProject? SelectedProject { get; private set; }

    /// <summary>Módulos leídos del menú lateral del proyecto.</summary>
    public IReadOnlyList<EnvironmentModuleLink> Modules { get; private set; } = [];

    /// <summary>Nombre del usuario que ha iniciado sesión, para poder decirlo en el panel.</summary>
    public string? SignedInUser { get; private set; }

    // --------------------------------------------------------------- Puesta en marcha

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (EnvironmentApi.OriginOf(_baseUrl) is null)
        {
            Fail("La dirección del entorno no es válida.",
                 "Revísala en Ajustes → Entorno común de datos. Debe empezar por https://");
            return;
        }

        try
        {
            // El entorno del navegador se crea con carpeta propia: es lo que hace que la
            // sesión sobreviva a cerrar CMPROYECTOSDESK y que cerrar sesión sea borrar una carpeta.
            var environment = await CoreWebView2Environment
                .CreateAsync(browserExecutableFolder: null, userDataFolder: _userDataFolder)
                .ConfigureAwait(true);

            await Browser.EnsureCoreWebView2Async(environment).ConfigureAwait(true);
        }
        catch (WebView2RuntimeNotFoundException)
        {
            Fail("Falta el componente WebView2 de Microsoft.",
                 "Es el navegador que Windows presta a las aplicaciones. Se instala desde " +
                 "https://developer.microsoft.com/microsoft-edge/webview2/ y después basta " +
                 "con volver a intentarlo.");
            return;
        }
        catch (Exception ex)
        {
            Fail("No se pudo preparar el navegador.", ex.Message);
            return;
        }

        var core = Browser.CoreWebView2;

        // Nada de menú contextual ni de F12 aquí dentro: esto es una pantalla de acceso,
        // no un navegador de uso general.
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.AreDevToolsEnabled = false;
        core.Settings.IsStatusBarEnabled = false;

        // Las ventanas emergentes se quedan dentro: un inicio de sesión que abriera una
        // ventana suelta dejaría al usuario con una pantalla huérfana y sin volver.
        core.NewWindowRequested += (_, args) =>
        {
            args.Handled = true;
            core.Navigate(args.Uri);
        };

        core.BasicAuthenticationRequested += OnServerAuthenticationRequested;
        core.WebMessageReceived += OnWebMessageReceived;
        core.NavigationCompleted += OnNavigationCompleted;

        // El navegador se muestra antes de navegar, y no cuando ya se sabe que hace falta
        // iniciar sesión. Medido: con el control colapsado la navegación se queda a medias
        // y NavigationCompleted no llega nunca, así que la ventana se quedaba en
        // «Conectando con el entorno…» aunque el servidor respondiera en dos décimas.
        BusyText.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;

        ShowStep("Conectando con el entorno…", _baseUrl, SymbolRegular.Globe24);
        core.Navigate(_baseUrl);
    }

    // ------------------------------------------------- Contraseña del propio servidor

    /// <summary>
    /// El servidor pide credenciales antes de servir nada. Se atienden aquí en vez de dejar
    /// el diálogo que trae el navegador porque ese no las conserva entre aperturas: el
    /// usuario tendría que escribirlas cada vez que abriera esta ventana.
    /// </summary>
    private void OnServerAuthenticationRequested(
        object? sender, CoreWebView2BasicAuthenticationRequestedEventArgs e)
    {
        var origin = EnvironmentApi.OriginOf(e.Uri) ?? e.Uri;

        // Se aplaza la respuesta: enseñar un diálogo desde dentro del propio evento
        // reentraría en el bucle de mensajes con el navegador a la espera.
        var deferral = e.GetDeferral();

        Dispatcher.BeginInvoke(new Action(() =>
        {
            using (deferral)
            {
                var failed = _serverAuthAttempts > 0;
                _serverAuthAttempts++;

                // En el primer intento se prueban las guardadas. Si el servidor vuelve a
                // preguntar es que ya no valen, así que se borran y se piden de nuevo.
                if (!failed && _credentials.Load(origin) is { } saved)
                {
                    e.Response.UserName = saved.User;
                    e.Response.Password = saved.Password;

                    ShowStep("Entrando en el servidor…",
                             "Con la contraseña guardada en este equipo.",
                             SymbolRegular.LockClosed24);
                    return;
                }

                if (failed)
                {
                    _credentials.Clear();
                }

                var dialog = new ServerCredentialsWindow(origin, failed) { Owner = this };

                if (dialog.ShowDialog() != true || dialog.Credential is not { } typed)
                {
                    e.Cancel = true;
                    Fail("Sin la contraseña del servidor no se puede entrar.",
                         "Vuelve a intentarlo cuando la tengas a mano.");
                    return;
                }

                e.Response.UserName = typed.User;
                e.Response.Password = typed.Password;

                if (dialog.Remember)
                {
                    _credentials.Save(origin, typed);
                }
                else
                {
                    _credentials.Clear();
                }
            }
        }));
    }

    // ---------------------------------------------------------------- Navegación

    private async void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_closing)
        {
            return;
        }

        // Se ha abierto el proyecto: toca leer su menú lateral.
        if (_awaitingSidebar)
        {
            await Browser.CoreWebView2.ExecuteScriptAsync(EnvironmentSidebar.ReadScript)
                .ConfigureAwait(true);
            return;
        }

        if (_signedIn)
        {
            return;
        }

        // Solo se pregunta si seguimos en el servidor del entorno. Si el acceso ha saltado
        // a otro sitio —un proveedor de identidad, por ejemplo— una petición relativa iría
        // a parar allí y la respuesta no significaría nada.
        if (!EnvironmentApi.SameOrigin(Browser.Source?.ToString(), _baseUrl))
        {
            ShowSignIn();
            return;
        }

        await ProbeAsync("me", EnvironmentApi.CurrentUserPath).ConfigureAwait(true);
    }

    // ------------------------------------------------------- Diálogo con el navegador

    /// <summary>
    /// Lanza una petición a la API desde dentro de la página y devuelve la respuesta por
    /// mensaje.
    ///
    /// Se hace así, y no con <c>ExecuteScriptAsync</c> a secas, porque ese método no espera
    /// a las promesas: devolvería el objeto de la promesa, no su resultado. El mensaje sí
    /// llega cuando la petición ha terminado de verdad.
    /// </summary>
    private Task ProbeAsync(string tag, string path)
    {
        var script = $$"""
            (function () {
              var tag = {{JsonSerializer.Serialize(tag)}};
              var send = function (status, body) {
                window.chrome.webview.postMessage(
                  JSON.stringify({ tag: tag, status: status, body: body }));
              };
              try {
                fetch({{JsonSerializer.Serialize(path)}}, {
                  credentials: 'same-origin',
                  headers: { 'Accept': 'application/json' }
                }).then(function (r) {
                  return r.text().then(function (t) { send(r.status, t); });
                }).catch(function (err) { send(0, String(err)); });
              } catch (err) { send(0, String(err)); }
            })();
            """;

        return Browser.CoreWebView2.ExecuteScriptAsync(script);
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string raw;

        try
        {
            raw = e.TryGetWebMessageAsString();
        }
        catch (ArgumentException)
        {
            // Mensaje que no es texto: no es nuestro.
            return;
        }

        string tag;
        int status;
        string body;

        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;

            tag = root.GetProperty("tag").GetString() ?? string.Empty;
            status = root.GetProperty("status").GetInt32();
            body = root.GetProperty("body").GetString() ?? string.Empty;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            return;
        }

        switch (tag)
        {
            case "me":
                await HandleUserAsync(status, body).ConfigureAwait(true);
                break;

            case "projects":
                await HandleProjectsAsync(status, body).ConfigureAwait(true);
                break;

            case "sidebar":
                HandleSidebar(body);
                break;
        }
    }

    private async Task HandleUserAsync(int status, string body)
    {
        if (status != 200 || EnvironmentApi.ReadSignedInUser(body) is not { } user)
        {
            ShowSignIn();
            return;
        }

        _signedIn = true;
        SignedInUser = user;

        await PersistSessionAsync().ConfigureAwait(true);

        SignOutButton.Visibility = Visibility.Visible;

        // Si solo se venía a refrescar los módulos, no hay nada que elegir.
        if (_mode == EnvironmentAccessMode.RefreshModules && _currentProject is { Length: > 0 })
        {
            SelectedProject = new EnvironmentProject(_currentProject, _currentProject);
            OpenProjectAndReadModules();
            return;
        }

        // El navegador sigue a la vista mientras se piden los proyectos: es él quien lanza
        // las peticiones, y oculto las deja a medias igual que dejaba la navegación.
        ShowStep($"Hola, {user}", "Buscando tus proyectos…", SymbolRegular.PersonAccounts24);

        _page = 0;
        _projects.Clear();

        await RequestNextPageAsync().ConfigureAwait(true);
    }

    private async Task HandleProjectsAsync(int status, string body)
    {
        if (status != 200)
        {
            Fail("El entorno no ha devuelto la lista de proyectos.",
                 $"Respondió con el código {status}. Comprueba que la dirección de Ajustes " +
                 "apunta a tu instalación de CMPROYECTOSBIM.");
            return;
        }

        var page = EnvironmentApi.ReadProjects(body);
        _projects.AddRange(page);

        if (_expectedTotal == 0)
        {
            _expectedTotal = EnvironmentApi.ReadTotal(body);
        }

        // Quedan páginas mientras el servidor diga que hay más de los que llevamos y la
        // última haya traído algo: si viene vacía se para, para no pedir en bucle.
        if (page.Count > 0 && _projects.Count < _expectedTotal)
        {
            await RequestNextPageAsync().ConfigureAwait(true);
            return;
        }

        ShowProjects();
    }

    /// <summary>
    /// Recoge el menú lateral del proyecto. Si no se ha podido leer nada no se inventa una
    /// lista: se dice y se deja el árbol como estaba, que es preferible a llenar el panel de
    /// enlaces que no corresponden a este proyecto.
    /// </summary>
    private void HandleSidebar(string body)
    {
        _awaitingSidebar = false;

        var modules = EnvironmentSidebar.Read(body, _baseUrl);

        if (modules.Count == 0)
        {
            Fail("No se pudo leer el menú del proyecto.",
                 "El proyecto se abrió, pero su menú lateral no apareció donde se esperaba. " +
                 "Si el entorno se ha actualizado hace poco, avísame y ajusto la lectura.");

            SelectedProject = null;
            return;
        }

        Modules = modules;
        DialogResult = true;
    }

    private Task RequestNextPageAsync()
    {
        _page++;
        return ProbeAsync("projects", EnvironmentApi.ProjectsPath(_page));
    }

    /// <summary>
    /// Convierte la cookie de sesión en una con caducidad, para que el inicio de sesión
    /// sea de verdad una sola vez y no una por cada apertura de esta ventana.
    /// </summary>
    private async Task PersistSessionAsync()
    {
        try
        {
            var manager = Browser.CoreWebView2.CookieManager;
            var cookies = await manager.GetCookiesAsync(_baseUrl).ConfigureAwait(true);

            foreach (var cookie in cookies.Where(c => c.IsSession))
            {
                cookie.Expires = DateTime.Now.AddDays(SessionDays);
                manager.AddOrUpdateCookie(cookie);
            }
        }
        catch (Exception)
        {
            // Que no se pueda alargar la sesión no impide trabajar: solo significa que el
            // usuario tendrá que volver a entrar la próxima vez.
        }
    }

    // ------------------------------------------------------------------ Fases visibles

    private void ShowSignIn()
    {
        BusyText.Visibility = Visibility.Collapsed;
        ProjectPanel.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        AcceptButton.IsEnabled = false;

        ShowStep("Inicia sesión en el entorno",
                 "Escribe tu usuario y tu contraseña como lo harías en el navegador. " +
                 "CMPROYECTOSDESK no las ve ni las guarda.",
                 SymbolRegular.LockClosed24);
    }

    private void ShowProjects()
    {
        BusyText.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Collapsed;
        ProjectPanel.Visibility = Visibility.Visible;

        ShowStep("Elige proyecto",
                 "Se abrirá para leer su menú lateral: los módulos que aparezcan en el panel " +
                 "serán exactamente los que tú ves en él.",
                 SymbolRegular.Folder24);

        ApplyFilter();

        StatusText.Text = _projects.Count == 1
            ? "1 proyecto disponible."
            : $"{_projects.Count} proyectos disponibles.";

        if (_projects.Count == 0)
        {
            ShowStep("No hay proyectos a la vista",
                     "Tu usuario no es miembro de ningún proyecto activo en este entorno.",
                     SymbolRegular.Warning24);
            return;
        }

        // Se preselecciona el que ya estuviera configurado: cambiar de proyecto y volver al
        // mismo son cosas distintas, y conviene ver de dónde se parte.
        if (_currentProject is { Length: > 0 })
        {
            ProjectList.SelectedItem = ProjectList.Items
                .OfType<EnvironmentProject>()
                .FirstOrDefault(p => string.Equals(
                    p.Identifier, _currentProject, StringComparison.OrdinalIgnoreCase));

            ProjectList.ScrollIntoView(ProjectList.SelectedItem);
        }

        ProjectFilter.Focus();
    }

    /// <summary>Abre el proyecto elegido para poder leer su menú.</summary>
    private void OpenProjectAndReadModules()
    {
        if (SelectedProject is not { } project)
        {
            return;
        }

        _awaitingSidebar = true;

        ProjectPanel.Visibility = Visibility.Collapsed;
        BusyText.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Visible;
        AcceptButton.IsEnabled = false;

        ShowStep($"Leyendo los módulos de {project.Name}…",
                 "Se abre el proyecto para tomar su menú lateral tal y como tú lo ves.",
                 SymbolRegular.DocumentSearch24);

        Browser.CoreWebView2.Navigate(EnvironmentSidebar.ProjectUrl(_baseUrl, project.Identifier));
    }

    private void ApplyFilter()
    {
        var term = (ProjectFilter.Text ?? string.Empty).Trim();

        var visible = term.Length == 0
            ? _projects
            : _projects.Where(p =>
                p.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                || p.Identifier.Contains(term, StringComparison.OrdinalIgnoreCase))
                .ToList();

        ProjectList.ItemsSource = visible
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    private void ShowStep(string title, string hint, SymbolRegular symbol)
    {
        StepTitle.Text = title;
        StepHint.Text = hint;
        StepIcon.Symbol = symbol;
    }

    private void Fail(string title, string detail)
    {
        BusyText.Visibility = Visibility.Collapsed;
        Browser.Visibility = Visibility.Collapsed;
        ProjectPanel.Visibility = Visibility.Collapsed;
        AcceptButton.IsEnabled = false;
        _awaitingSidebar = false;

        ShowStep(title, detail, SymbolRegular.Warning24);
        StatusText.Text = string.Empty;
    }

    // ----------------------------------------------------------------------- Acciones

    private void OnFilterChanged(object sender, TextChangedEventArgs e)
    {
        if (ProjectPanel.Visibility == Visibility.Visible)
        {
            ApplyFilter();
        }
    }

    private void OnProjectDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ProjectList.SelectedItem is EnvironmentProject)
        {
            OnAccept(sender, e);
        }
    }

    /// <summary>
    /// Elegir proyecto no cierra la ventana: aún queda abrirlo y leer sus módulos, que es
    /// lo que de verdad se ha venido a buscar.
    /// </summary>
    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (ProjectList.SelectedItem is not EnvironmentProject project)
        {
            return;
        }

        SelectedProject = project;
        OpenProjectAndReadModules();
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;

    /// <summary>
    /// Cierra la sesión sin salir de la ventana: se borran las cookies y la contraseña
    /// guardada del servidor, y se vuelve a la pantalla de acceso.
    /// </summary>
    private void OnSignOut(object sender, RoutedEventArgs e)
    {
        Browser.CoreWebView2.CookieManager.DeleteAllCookies();
        _credentials.Clear();

        _signedIn = false;
        _awaitingSidebar = false;
        _serverAuthAttempts = 0;
        SignedInUser = null;
        _projects.Clear();
        _expectedTotal = 0;
        _page = 0;

        SignOutButton.Visibility = Visibility.Collapsed;
        StatusText.Text = "Sesión cerrada.";

        ShowSignIn();
        Browser.CoreWebView2.Navigate(_baseUrl);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _closing = true;

        // Soltar el navegador libera la carpeta de sesión. Sin esto, «cerrar sesión» desde
        // Ajustes —que borra esa carpeta— fallaría por tener archivos en uso.
        Browser.Dispose();
    }
}
