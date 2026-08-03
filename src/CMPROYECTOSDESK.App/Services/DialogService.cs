using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Services;

/// <summary>
/// Todo lo que implica abrir una ventana o preguntarle algo al usuario pasa por aquí.
///
/// El modelo de vista no crea ventanas: así la lógica del panel se puede seguir sin tener
/// que ir mirando qué diálogo sale en cada rama, y cambiar un diálogo no obliga a tocar la
/// lógica.
/// </summary>
public sealed class DialogService
{
    private readonly IBrowserCatalog _browsers;
    private readonly EnvironmentSessionService _environment;
    private readonly ServerCredentialStore _serverCredentials;
    private int _modalDepth;

    public DialogService(
        IBrowserCatalog browsers,
        EnvironmentSessionService environment,
        ServerCredentialStore serverCredentials)
    {
        _browsers = browsers;
        _environment = environment;
        _serverCredentials = serverCredentials;
    }

    /// <summary>
    /// Hay un diálogo abierto. El panel lo consulta para no esconderse mientras el usuario
    /// está eligiendo un archivo: el cursor sale del panel, pero la interacción sigue viva.
    /// </summary>
    public bool IsModalOpen => _modalDepth > 0;

    /// <summary>Se dispara al abrirse y al cerrarse cualquier diálogo.</summary>
    public event EventHandler? ModalStateChanged;

    /// <summary>
    /// Ventana sobre la que se centran los diálogos. Se resuelve en el momento en vez de
    /// inyectarse para no crear un ciclo de dependencias con el panel.
    /// </summary>
    private static Window? Owner =>
        System.Windows.Application.Current?.Windows.OfType<PanelWindow>().FirstOrDefault();

    private IDisposable BeginModal()
    {
        _modalDepth++;
        ModalStateChanged?.Invoke(this, EventArgs.Empty);
        return new ModalScope(this);
    }

    private void EndModal()
    {
        _modalDepth = Math.Max(0, _modalDepth - 1);
        ModalStateChanged?.Invoke(this, EventArgs.Empty);
    }

    private sealed class ModalScope(DialogService owner) : IDisposable
    {
        public void Dispose() => owner.EndModal();
    }

    /// <summary>Selector de archivo (§6).</summary>
    public string? PickFile(string title = "Elegir archivo")
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            CheckFileExists = true,
            Multiselect = false,

            // Se destacan los formatos que CMPROYECTOSDESK clasifica, pero sin impedir ningún otro.
            Filter =
                "Todos los archivos|*.*|" +
                "Documentos de Word|*.doc;*.docx;*.docm;*.rtf;*.odt|" +
                "Libros de Excel|*.xls;*.xlsx;*.xlsm;*.csv|" +
                "Presentaciones|*.ppt;*.pptx;*.pptm|" +
                "Documentos PDF|*.pdf",
        };

        using var scope = BeginModal();
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Dónde guardar la copia del panel: ajustes, árbol y todo lo vinculado.</summary>
    public string? PickBackupToSave(string suggestedName)
    {
        var dialog = new SaveFileDialog
        {
            Title = "Guardar la configuración y las pestañas",
            FileName = suggestedName,
            DefaultExt = ".json",
            AddExtension = true,
            OverwritePrompt = true,
            Filter = "Copia de CMPROYECTOSDESK|*.json|Todos los archivos|*.*",
        };

        using var scope = BeginModal();
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Qué copia se quiere restaurar.</summary>
    public string? PickBackupToOpen()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Importar configuración y pestañas",
            CheckFileExists = true,
            Multiselect = false,
            Filter = "Copia de CMPROYECTOSDESK|*.json|Todos los archivos|*.*",
        };

        using var scope = BeginModal();
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Selector de carpeta (§15).</summary>
    public string? PickFolder(string title = "Elegir carpeta")
    {
        var dialog = new OpenFolderDialog
        {
            Title = title,
            Multiselect = false,
        };

        using var scope = BeginModal();
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    /// <summary>Selector de programa (§6).</summary>
    public string? PickApplication()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Elegir programa",
            CheckFileExists = true,
            Filter = "Programas y accesos directos|*.exe;*.lnk;*.bat;*.cmd|Todos los archivos|*.*",
        };

        using var scope = BeginModal();
        return dialog.ShowDialog() == true ? dialog.FileName : null;
    }

    /// <summary>Alta de página web con navegador y perfil (§14).</summary>
    public (WorkspaceResource Resource, string Name)? AskForWebPage()
    {
        var window = new AddWebPageWindow(_browsers) { Owner = Owner };

        using var scope = BeginModal();

        return window.ShowDialog() == true && window.Resource is not null
            ? (window.Resource, window.ResourceName)
            : null;
    }

    /// <summary>Panel de ajustes. Devuelve los ajustes nuevos, o <c>null</c> si se canceló (§24).</summary>
    public ApplicationSettings? AskForSettings(
        ApplicationSettings current,
        IMonitorService monitors,
        IStartupRegistration startup,
        IGlobalHotkeyService hotkeys)
    {
        var window = new SettingsWindow(current, monitors, startup, hotkeys, _environment)
        {
            Owner = Owner,
        };

        using var scope = BeginModal();

        return window.ShowDialog() == true ? window.Result : null;
    }

    /// <summary>Lo que trae la ventana del entorno: el proyecto y los módulos de su menú.</summary>
    public readonly record struct EnvironmentAccessResult(
        Application.Services.EnvironmentProject Project,
        IReadOnlyList<Application.Services.EnvironmentModuleLink> Modules);

    /// <summary>
    /// Acceso al entorno común de datos: inicio de sesión en el navegador incrustado,
    /// elección de proyecto y lectura de su menú lateral. Devuelve <c>null</c> si se
    /// canceló o si no se pudo leer el menú.
    /// </summary>
    public EnvironmentAccessResult? AskForEnvironmentProject(
        string baseUrl,
        string? currentProject,
        string userDataFolder,
        EnvironmentAccessMode mode)
    {
        var window = new EnvironmentAccessWindow(
            baseUrl, currentProject, userDataFolder, mode, _serverCredentials)
        {
            Owner = Owner,
        };

        using var scope = BeginModal();

        return window.ShowDialog() == true && window.SelectedProject is { } project
            ? new EnvironmentAccessResult(project, window.Modules)
            : null;
    }

    /// <summary>
    /// Señalar una ventana con el ratón para vincularla (§16).
    ///
    /// Mientras dura, un marco resalta la ventana que hay bajo el cursor. El marco se crea
    /// y se destruye aquí, con la elección, en vez de mantenerse vivo escondido: es una
    /// ventana con halo y animación, y no tiene sentido que ocupe memoria el resto del día
    /// para un gesto que dura tres segundos.
    /// </summary>
    public async Task<WindowReference?> PickWindowAsync(
        IWindowPicker picker, IPanelWindowEffects effects, Color accent)
    {
        var highlight = new WindowHighlightWindow(effects);
        highlight.SetAccent(accent);

        void OnTargetChanged(object? sender, WindowReference? target) => highlight.Track(target);

        picker.TargetChanged += OnTargetChanged;

        // Cuenta como diálogo abierto para que el panel no se esconda a mitad del gesto: el
        // cursor se va del panel por definición, y sin esto desaparecería justo al empezar.
        using var scope = BeginModal();

        try
        {
            // Se muestra ya colocada fuera de la vista; el primer objetivo la traerá donde
            // toque. Mostrarla al vuelo daría un fotograma de marco en una esquina.
            highlight.Opacity = 0;
            highlight.Show();

            return await picker.PickAsync().ConfigureAwait(true);
        }
        finally
        {
            picker.TargetChanged -= OnTargetChanged;
            highlight.Close();
        }
    }

    /// <summary>Selector de ventana abierta para vincularla al panel (§16).</summary>
    public (WorkspaceResource Resource, string Name)? AskForOpenWindow(
        IWindowScanner scanner, WindowsIntegration.ShellIconProvider icons)
    {
        var window = new AddWindowWindow(scanner, icons) { Owner = Owner };

        using var scope = BeginModal();

        return window.ShowDialog() == true && window.Resource is not null
            ? (window.Resource, window.ResourceName)
            : null;
    }

    /// <summary>
    /// Confirmación de «quitar del panel» (§19). Deja claro que no se borra nada del
    /// equipo, que es la duda que frena a cualquiera ante un botón de eliminar.
    /// </summary>
    public bool ConfirmDetach(string name, int childCount, string? target)
    {
        var window = new ConfirmDetachWindow(name, childCount, target) { Owner = Owner };

        using var scope = BeginModal();
        return window.ShowDialog() == true;
    }

    /// <summary>
    /// Al vincular una ventana de navegador con varias pestañas: ¿la página o el grupo?
    ///
    /// Se pregunta siempre que haya más de una. Con una sola, las dos respuestas son la
    /// misma cosa y preguntar sería un trámite.
    /// </summary>
    public TabScopeChoice AskTabScope(int tabCount, int maxTabs)
    {
        var window = new TabScopeWindow(tabCount, maxTabs) { Owner = Owner };

        using var scope = BeginModal();
        window.ShowDialog();
        return window.Choice;
    }

    /// <summary>Qué hacer al desactivar una rama completa (§12).</summary>
    public BranchDeactivationChoice AskBranchDeactivation(string branchName, int resourceCount)
    {
        var window = new BranchDeactivationWindow(branchName, resourceCount) { Owner = Owner };

        using var scope = BeginModal();
        window.ShowDialog();
        return window.Choice;
    }

    /// <summary>
    /// Informa de los recursos que no se pudieron cerrar (§20). Se listan por nombre: saber
    /// cuál es el que pide guardar cambios es justo lo que el usuario necesita.
    /// </summary>
    public void ShowCloseProblems(IReadOnlyList<string> problems)
    {
        if (problems.Count == 0)
        {
            return;
        }

        using var scope = BeginModal();

        MessageBox.Show(
            "Algunos elementos no se han cerrado:\n\n" +
            string.Join('\n', problems.Select(p => "• " + p)) +
            "\n\nRevísalos: es probable que estén esperando a que guardes los cambios.",
            AppInfo.DisplayName,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    /// <summary>Diálogo de ruta rota con las cuatro salidas del §15.</summary>
    public BrokenResourceChoice AskAboutBrokenResource(string resourceName, string path, bool isFolder)
    {
        var window = new BrokenResourceWindow(resourceName, path, isFolder) { Owner = Owner };

        using var scope = BeginModal();
        window.ShowDialog();
        return window.Choice;
    }

    /// <summary>
    /// Pregunta qué hacer cuando el recurso ya está abierto y la preferencia es «preguntar»
    /// (§13).
    /// </summary>
    public OpenBehavior? AskDuplicateBehavior(string resourceName)
    {
        using var scope = BeginModal();

        var answer = MessageBox.Show(
            $"«{resourceName}» ya parece estar abierto.\n\n" +
            "Sí — traer al frente lo que ya está abierto\n" +
            "No — abrir otra copia\n" +
            "Cancelar — no hacer nada",
            AppInfo.DisplayName,
            MessageBoxButton.YesNoCancel,
            MessageBoxImage.Question);

        return answer switch
        {
            MessageBoxResult.Yes => OpenBehavior.BringToFront,
            MessageBoxResult.No => OpenBehavior.NewInstance,
            _ => null,
        };
    }

    public void ShowError(string message, string title = AppInfo.DisplayName)
    {
        using var scope = BeginModal();
        MessageBox.Show(message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    public bool Confirm(string message, string title = AppInfo.DisplayName)
    {
        using var scope = BeginModal();

        return MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)
            == MessageBoxResult.Yes;
    }
}
