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
/// Estado del árbol que ve el usuario (§5, §8, §9).
///
/// La jerarquía viva es la de <see cref="TreeManagementService"/>; aquí solo se refleja.
/// Tras cada cambio se reconstruyen los nodos de vista a partir de la fotografía del
/// servicio, conservando qué estaba seleccionado: reconstruir es más simple y más seguro
/// que ir parcheando el árbol a mano, y con unos miles de nodos es instantáneo.
/// </summary>
public partial class PanelViewModel : ObservableObject
{
    private readonly TreeManagementService _tree;
    private readonly DialogService _dialogs;
    private readonly IResourceLauncher _launcher;
    private readonly IOpenResourceLocator _locator;
    private readonly IWindowScanner _scanner;
    private readonly ResourceStateService _states;
    private readonly ResourceActionService _actions;
    private readonly ResourceMemoryService _memory;
    private readonly BranchActivationService _branches;
    private readonly SampleTreeSeeder _seeder;
    private readonly ShellIconProvider _icons;
    private readonly ISettingsService _settings;
    private readonly EnvironmentSessionService _environment;
    private readonly IWindowPicker _picker;
    private readonly IWindowContentResolver _content;
    private readonly IPanelWindowEffects _effects;
    private readonly ILogger<PanelViewModel> _logger;

    /// <summary>Hay una elección de ventana en curso: el botón lo refleja mientras dura.</summary>
    [ObservableProperty]
    private bool _isPickingWindow;

    [ObservableProperty]
    private NodeViewModel? _selectedNode;

    [ObservableProperty]
    private bool _isEmpty = true;

    /// <summary>Mensaje breve bajo el árbol: confirma acciones y explica los rechazos.</summary>
    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Texto del buscador (§18).</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>Hay una búsqueda en curso: el panel muestra resultados en vez del árbol.</summary>
    [ObservableProperty]
    private bool _isSearching;

    /// <summary>Resumen de la búsqueda: número de resultados o aviso de que no hay ninguno.</summary>
    [ObservableProperty]
    private string _searchSummary = string.Empty;

    public PanelViewModel(
        TreeManagementService tree,
        DialogService dialogs,
        IResourceLauncher launcher,
        IOpenResourceLocator locator,
        IWindowScanner scanner,
        ResourceStateService states,
        ResourceActionService actions,
        ResourceMemoryService memory,
        BranchActivationService branches,
        SampleTreeSeeder seeder,
        ShellIconProvider icons,
        ISettingsService settings,
        EnvironmentSessionService environment,
        IWindowPicker picker,
        IWindowContentResolver content,
        IPanelWindowEffects effects,
        ILogger<PanelViewModel> logger)
    {
        _tree = tree;
        _dialogs = dialogs;
        _launcher = launcher;
        _locator = locator;
        _scanner = scanner;
        _states = states;
        _actions = actions;
        _memory = memory;
        _branches = branches;
        _seeder = seeder;
        _icons = icons;
        _settings = settings;
        _environment = environment;
        _picker = picker;
        _content = content;
        _effects = effects;
        _logger = logger;

        Roots = new ObservableCollection<NodeViewModel>();
        BoardRoots = new ObservableCollection<NodeViewModel>();
    }

    public ObservableCollection<NodeViewModel> Roots { get; }

    /// <summary>
    /// El kanban, aparte del resto del arbol.
    ///
    /// Va en su propia coleccion porque se dibuja en su propio sitio: anclado abajo del panel,
    /// encima de los botones. Dentro del arbol quedaba a merced de lo que hubiera encima, y lo
    /// que se pidio es que este siempre ahi, en la parte inferior.
    /// </summary>
    public ObservableCollection<NodeViewModel> BoardRoots { get; }

    /// <summary>
    /// Todas las filas, esten donde esten. El arbol y el kanban se dibujan en dos sitios pero
    /// son el mismo panel: los estados, la busqueda y la seleccion los recorren juntos.
    /// </summary>
    public IEnumerable<NodeViewModel> AllNodes =>
        EnumerateAll(Roots).Concat(EnumerateAll(BoardRoots));

    /// <summary>
    /// Lo que se sabía del estado de cada fila antes de rehacer el árbol. Es lo que evita el
    /// bandazo a «Cerrado» cada vez que se mueve algo.
    /// </summary>
    private Dictionary<Guid, ResourceState>? _previousStates;

    /// <summary>Resultados de la búsqueda, cada uno con su ruta jerárquica (§18).</summary>
    public ObservableCollection<SearchResultViewModel> SearchResults { get; } = new();

    /// <summary>
    /// Lo que tarda una operación en merecer barra de progreso.
    ///
    /// Por debajo de esto, la barra sería un destello: aparece y desaparece antes de que se
    /// pueda leer, y eso no se percibe como «trabajando» sino como un parpadeo. Ciento
    /// veinte milisegundos es el orden en el que el ojo empieza a notar una espera.
    /// </summary>
    private static readonly TimeSpan ProgressThreshold = TimeSpan.FromMilliseconds(120);

    /// <summary>
    /// Lo que se queda la barra una vez ha aparecido, aunque la operación ya haya
    /// terminado. Sin este mínimo, una operación que tarde justo el umbral la haría
    /// aparecer y quitarse de golpe, que es el destello que se quería evitar.
    /// </summary>
    private static readonly TimeSpan ProgressMinimum = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Ejecuta una acción sobre una fila dando cuenta de ella: la marca como ocupada y, si
    /// tarda lo suficiente, enseña la barra de progreso el tiempo necesario para que se lea.
    ///
    /// Aquí vive la única razón de las dos constantes de arriba: que el usuario sepa que su
    /// clic ha entrado y que algo se está abriendo, sin que las operaciones instantáneas
    /// produzcan un pestañeo.
    /// </summary>
    private async Task RunWithProgressAsync(NodeViewModel node, Func<Task> action)
    {
        node.IsBusy = true;

        var work = action();

        // Se espera el umbral. Si la operación aún no ha terminado, es que va a tardar lo
        // bastante como para que valga la pena contarlo.
        var threshold = Task.Delay(ProgressThreshold);

        if (await Task.WhenAny(work, threshold).ConfigureAwait(true) == threshold
            && !work.IsCompleted)
        {
            node.ShowsProgress = true;
        }

        var shownAt = Environment.TickCount64;

        try
        {
            await work.ConfigureAwait(true);
        }
        finally
        {
            if (node.ShowsProgress)
            {
                var visible = TimeSpan.FromMilliseconds(Environment.TickCount64 - shownAt);

                if (visible < ProgressMinimum)
                {
                    await Task.Delay(ProgressMinimum - visible).ConfigureAwait(true);
                }

                node.ShowsProgress = false;
            }

            node.IsBusy = false;
            node.IsPressed = false;
        }
    }

    /// <summary>Carga inicial del árbol desde la base de datos.</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _tree.ReloadAsync(cancellationToken).ConfigureAwait(true);
        Rebuild();
        await RefreshStatesAsync().ConfigureAwait(true);
    }

    // ------------------------------------------------------------- Reconstrucción

    /// <summary>Rehace los nodos de vista a partir de la fotografía actual del árbol.</summary>
    public void Rebuild()
    {
        var previousSelection = SelectedNode?.Id;
        var editing = AllNodes.FirstOrDefault(n => n.IsEditing)?.Id;

        // Lo que ya se sabía del estado de cada fila se conserva al rehacer el árbol.
        //
        // Sin esto, mover una cosa dejaba el panel entero en «Cerrado» durante la décima de
        // segundo que tarda la comprobación de verdad, y luego todo volvía a su sitio. Ese
        // parpadeo no informa de nada: la ventana de VS Code no se ha cerrado porque hayas
        // arrastrado un archivo a otra carpeta. Se parte de lo último que se sabía y la
        // comprobación posterior lo confirma o lo corrige, sin dar el bandazo.
        _previousStates = AllNodes
            .Where(n => n.Resource is not null)
            .GroupBy(n => n.Id)
            .ToDictionary(g => g.Key, g => g.First().State);

        Roots.Clear();
        BoardRoots.Clear();

        foreach (var root in _tree.Current.Roots)
        {
            var construido = BuildBranch(root, parent: null);

            // El kanban se saca del árbol y se lleva a su propia colección: la vista lo
            // dibuja anclado abajo, encima de los botones, y no flotando detrás de lo que
            // haya crecido arriba.
            if (root.IsBoardGroup)
            {
                BoardRoots.Add(construido);
            }
            else
            {
                Roots.Add(construido);
            }
        }

        IsEmpty = Roots.Count == 0;

        if (previousSelection is { } id)
        {
            var restored = AllNodes.FirstOrDefault(n => n.Id == id);
            if (restored is not null)
            {
                restored.IsSelected = true;
                SelectedNode = restored;
            }
            else
            {
                SelectedNode = null;
            }
        }

        if (editing is { } editingId)
        {
            BeginEditing(editingId);
        }
    }

    private NodeViewModel BuildBranch(WorkspaceNode model, NodeViewModel? parent)
    {
        var vm = new NodeViewModel(model) { Parent = parent };

        if (model.Resource is { } resource)
        {
            vm.ShellIcon = _icons.GetIcon(resource);

            // Con las vistas previas encendidas, las filas con ventana viva se quedan sin
            // globo de texto: lo enseña la burbuja, y los dos a la vez se tapan.
            vm.LivePreviews = _settings.Current.ShowLiveThumbnails;

            // Estado de partida: si la fila ya existía —esto es una reconstrucción, no un
            // arranque— se hereda lo que se sabía de ella. Si es nueva, lo único que se
            // puede afirmar sin mirar las ventanas del sistema es si su destino existe. La
            // comprobación completa de los nueve estados del §10 llega enseguida con el
            // escáner de ventanas y confirma o corrige.
            vm.State = _previousStates?.TryGetValue(model.Id, out var known) == true
                ? known
                : _locator.TargetExists(resource)
                    ? ResourceState.Closed
                    : ResourceState.NotFound;
        }

        foreach (var child in _tree.Current.ChildrenOf(model.Id))
        {
            vm.Children.Add(BuildBranch(child, vm));
        }

        return vm;
    }

    /// <summary>Selecciona un nodo por su identificador y despliega sus padres.</summary>
    public void SelectNode(Guid nodeId)
    {
        var node = AllNodes.FirstOrDefault(n => n.Id == nodeId);
        if (node is null)
        {
            return;
        }

        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }

        node.IsSelected = true;
        SelectedNode = node;
    }

    private void BeginEditing(Guid nodeId)
    {
        var node = AllNodes.FirstOrDefault(n => n.Id == nodeId);
        if (node is null)
        {
            return;
        }

        // Se despliegan los padres para que la caja de edición quede a la vista.
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.IsExpanded = true;
        }

        node.IsSelected = true;
        SelectedNode = node;
        node.IsEditing = true;
    }

    /// <summary>Recorrido en profundidad de todos los nodos de vista.</summary>
    public static IEnumerable<NodeViewModel> EnumerateAll(IEnumerable<NodeViewModel> nodes)
    {
        foreach (var node in nodes)
        {
            yield return node;

            foreach (var child in EnumerateAll(node.Children))
            {
                yield return child;
            }
        }
    }
}
