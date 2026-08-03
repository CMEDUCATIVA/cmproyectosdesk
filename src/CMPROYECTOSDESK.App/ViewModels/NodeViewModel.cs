using System.Collections.ObjectModel;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Wpf.Ui.Controls;

namespace CMPROYECTOSDESK.App.ViewModels;

/// <summary>
/// Un nodo tal y como lo ve el panel. Envuelve al <see cref="WorkspaceNode"/> del dominio
/// y le añade lo que solo importa en pantalla: si está seleccionado, si se está editando
/// su nombre y si es el destino actual de un arrastre.
/// </summary>
public partial class NodeViewModel : ObservableObject
{
    [ObservableProperty]
    private string _displayName = string.Empty;

    [ObservableProperty]
    private bool _isExpanded;

    [ObservableProperty]
    private bool _isSelected;

    /// <summary>El nombre está en modo edición tras un doble clic o F2 (§7).</summary>
    [ObservableProperty]
    private bool _isEditing;

    /// <summary>Se está arrastrando algo encima de este nodo (§8).</summary>
    [ObservableProperty]
    private bool _isDropTarget;

    /// <summary>El destino bajo el cursor no admite lo que se arrastra (§8).</summary>
    [ObservableProperty]
    private bool _isInvalidDropTarget;

    /// <summary>Icono real que el shell asigna al archivo, la carpeta o el programa (§6).</summary>
    [ObservableProperty]
    private ImageSource? _shellIcon;

    /// <summary>Estado comprobado del recurso (§10).</summary>
    [ObservableProperty]
    private ResourceState _state = ResourceState.Closed;

    /// <summary>Se está ejecutando una operación sobre este nodo.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>
    /// El usuario acaba de apretar esta fila.
    ///
    /// Se enciende al **bajar** el botón del ratón, no al soltarlo. Es lo que cierra el
    /// medio segundo que la acción tiene que esperar para saber si viene un segundo clic:
    /// sin esto, ese rato es silencio absoluto y quien pulsa cree que no ha entrado el clic
    /// y vuelve a pulsar.
    /// </summary>
    [ObservableProperty]
    private bool _isPressed;

    /// <summary>
    /// Hay que enseñar la barra de progreso.
    ///
    /// No es lo mismo que <see cref="IsBusy"/>: una operación que termina en ochenta
    /// milisegundos no debe llegar a pintarla. Un destello así no se lee como «trabajando»,
    /// se lee como un parpadeo. Quien decide es
    /// <c>PanelViewModel.RunWithProgressAsync</c>, con dos reglas: no aparece si la
    /// operación es más rápida que el umbral, y si aparece se queda un mínimo digno.
    /// </summary>
    [ObservableProperty]
    private bool _showsProgress;

    public NodeViewModel(WorkspaceNode model)
    {
        ArgumentNullException.ThrowIfNull(model);

        Model = model;
        _displayName = model.CustomName;
        _isExpanded = model.IsExpanded;

        Children = new ObservableCollection<NodeViewModel>();
        Children.CollectionChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(ChildCount));
            OnPropertyChanged(nameof(HasChildren));
        };
    }

    public WorkspaceNode Model { get; }

    public Guid Id => Model.Id;

    public Guid? ParentId => Model.ParentId;

    public ObservableCollection<NodeViewModel> Children { get; }

    public NodeViewModel? Parent { get; internal set; }

    public bool IsBranch => Model.IsBranch;

    /// <summary>Es una hoja con un recurso detrás, o sea algo que se puede abrir.</summary>
    public bool IsResource => !Model.IsBranch && Model.Resource is not null;

    /// <summary>Es un nodo de sistema: no se quita ni admite ramas dentro.</summary>
    public bool IsProtected => Model.IsProtected;

    /// <summary>Es una de las columnas fijas del tablero.</summary>
    public bool IsBoardColumn => Model.IsBoardColumn;

    /// <summary>Es la tarjeta del kanban: el marco que envuelve a las tres columnas.</summary>
    public bool IsBoardGroup => Model.IsBoardGroup;

    /// <summary>
    /// Es la raíz del entorno común de datos. Se dibuja sin icono, sin botones y sin punto
    /// de estado: no es un recurso ni una carpeta, es la puerta de entrada al entorno.
    /// </summary>
    public bool IsEnvironmentRoot => Model.IsEnvironmentRoot;

    /// <summary>Fila normal: la que lleva icono, botones y estado.</summary>
    public bool ShowsRowChrome => !Model.IsEnvironmentRoot && !Model.IsBoardGroup;

    /// <summary>
    /// Lleva el distintivo de estado con su palabra: «Abierto», «Cerrado»…
    ///
    /// Solo los recursos. Un punto de color hay que aprendérselo —azul era minimizado, ¿o
    /// era ámbar?—, y el sitio para ponerlo por escrito lo tienen ellos, que ya cedieron las
    /// columnas de los botones. Una rama no: su punto resume lo que contiene, y no hay una
    /// palabra corta que diga «tres abiertos de cinco».
    /// </summary>
    public bool ShowsStateChip => !Model.IsBranch && !Model.IsEnvironmentRoot;

    /// <summary>Lleva el punto de estado: las ramas, ahora que los recursos usan palabra.</summary>
    public bool ShowsStateDot =>
        Model.IsBranch && !Model.IsEnvironmentRoot && !Model.IsBoardGroup;

    /// <summary>
    /// Lleva los botones de activar y desactivar la rama entera (§12).
    ///
    /// Son solo de las ramas: un recurso se abre pulsando su nombre. Y el entorno común,
    /// aunque por dentro sea una rama, es la cabecera de su sección y no admite botones —su
    /// única acción propia es cambiar de proyecto, que tiene el suyo.
    /// </summary>
    public bool ShowsBranchActions =>
        Model.IsBranch && !Model.IsEnvironmentRoot && !Model.IsBoardGroup;

    /// <summary>
    /// El nombre se puede editar. El entorno común no: es el rótulo de una sección del
    /// programa, no una etiqueta del usuario, y editarlo por descuido con un doble clic
    /// dejaría la barra con un texto que no significa nada.
    /// </summary>
    public bool CanRename =>
        !Model.IsEnvironmentRoot && !Model.IsBoardGroup && !Model.IsBoardColumn;

    /// <summary>
    /// Cuántas columnas ocupa el nombre.
    ///
    /// El entorno común se las queda todas porque es una barra de título. Un recurso se
    /// queda con las de los botones, que ya no usa —se abre pulsando su nombre—, y así gana
    /// unos setenta píxeles de ancho: es la diferencia entre leer «Presupuesto 2026» o
    /// «Presupue…». Una rama las deja libres, porque sí lleva contador y botones.
    /// </summary>
    public int NameColumnSpan => Model switch
    {
        { IsEnvironmentRoot: true } => 5,
        { IsBoardGroup: true } => 5,
        { IsBranch: false } => 4,
        _ => 1,
    };

    /// <summary>
    /// Cuántos caracteres del nombre se pintan antes de los puntos suspensivos.
    ///
    /// Es un corte por número de letras, no por ancho, y esa es la gracia: el recorte por
    /// ancho deja cada fila cortada en un sitio distinto —una rama pierde setenta y cuatro
    /// píxeles en su contador y sus botones, y cada nivel de sangría se lleva catorce más—,
    /// así que el árbol se ve dentado. Con un tope fijo todas las filas se cortan a la
    /// misma altura y el bloque queda a plomo.
    /// </summary>
    public const int MaxLabelLength = 23;

    /// <summary>
    /// Texto que se pinta en la fila. El entorno común va en mayúsculas por ser un título
    /// de sección, y se hace aquí y no al guardar el nombre: así sigue en mayúsculas aunque
    /// el usuario lo renombre, y al editarlo ve su texto tal y como lo escribió.
    ///
    /// El entorno común tampoco se recorta: es el nombre del proyecto y va centrado a todo
    /// el ancho de su barra, donde no le estorba nadie.
    /// </summary>
    public string DisplayLabel => Model.IsEnvironmentRoot || Model.IsBoardGroup
        ? DisplayName.ToUpper(System.Globalization.CultureInfo.CurrentCulture)
        : Shorten(DisplayName);

    /// <summary>
    /// Recorta un nombre a <see cref="MaxLabelLength"/> caracteres y le añade los puntos
    /// suspensivos.
    ///
    /// Cuenta por caracteres de los que se ven, no por los de la cadena: una «é» compuesta o
    /// un emoji ocupan dos posiciones en memoria y una sola en pantalla, y cortar por la
    /// mitad de uno deja un símbolo roto. El espacio que queda al final se quita, que
    /// «Windows …» se lee peor que «Windows…».
    /// </summary>
    internal static string Shorten(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        var letters = new System.Globalization.StringInfo(name);

        return letters.LengthInTextElements <= MaxLabelLength
            ? name
            : letters.SubstringByTextElements(0, MaxLabelLength).TrimEnd() + "…";
    }

    public WorkspaceResource? Resource => Model.Resource;

    /// <summary>Destino del recurso, para la información emergente y el menú contextual.</summary>
    public string? Target => Model.Resource?.Path ?? Model.Resource?.Url;

    /// <summary>
    /// Texto de la información emergente: nombre y, debajo, a dónde apunta.
    ///
    /// En un grupo de pestañas no cabe la lista entera, así que se dice cuántas son y se
    /// enseña la primera: es lo que permite reconocerlo sin abrirlo.
    /// </summary>
    public string TooltipText
    {
        get
        {
            if (Model.Resource is { ResourceType: ResourceType.TabGroup } group
                && group.TabUrls.Count > 0)
            {
                return $"{DisplayName}\n{group.TabUrls.Count} pestañas\n{group.TabUrls[0]}";
            }

            return Target is { Length: > 0 } target ? $"{DisplayName}\n{target}" : DisplayName;
        }
    }

    /// <summary>El recurso apunta a algo que ya no existe (§15).</summary>
    public bool IsBroken => State == ResourceState.NotFound;

    /// <summary>Hay algo abierto: en un recurso, su ventana; en una rama, alguno de sus hijos.</summary>
    public bool IsOpen => State is ResourceState.Active or ResourceState.Minimized
        or ResourceState.PartiallyActive;

    /// <summary>
    /// Su ventana es la que está a la vista.
    ///
    /// Marca la fila con una franja de acento que se queda puesta. Sirve de mapa: con
    /// quince recursos en el panel, dice de un vistazo cuál de ellos es la ventana que
    /// tienes delante ahora mismo.
    /// </summary>
    public bool IsAtFront => IsResource && State == ResourceState.Active;

    /// <summary>
    /// Palabra que se lee en el distintivo.
    ///
    /// Cinco, no nueve: los tres estados que dicen «algo va mal» —no se encuentra, error,
    /// vínculo perdido— se resumen en «Error», porque para reaccionar basta con saber que
    /// hay que mirarlo. El detalle sigue estando en la información emergente del distintivo.
    /// </summary>
    public string StateChipText => State switch
    {
        ResourceState.Active => "Abierto",
        ResourceState.Minimized => "Minimizado",
        ResourceState.Opening => "Abriendo",
        ResourceState.Closing => "Cerrando",
        ResourceState.NotFound or ResourceState.Error or ResourceState.Unlinked => "Error",
        _ => "Cerrado",
    };

    /// <summary>
    /// Está a media faena: abriéndose o cerrándose. Es lo que enciende los tres puntos
    /// animados del distintivo, que es la única parte de la fila que se mueve.
    /// </summary>
    public bool IsWorking => State is ResourceState.Opening or ResourceState.Closing;

    /// <summary>
    /// Las vistas previas en vivo están encendidas en los ajustes. Lo pone el panel al
    /// construir la fila; aquí solo sirve para una cosa, saber si el globo de texto sobra.
    /// </summary>
    [ObservableProperty]
    private bool _livePreviews = true;

    /// <summary>
    /// Esta fila va a enseñar vista previa al pasar el ratón, así que su globo de texto
    /// sobra: los dos a la vez se solapan, y el globo, que sale más tarde, acaba tapando la
    /// imagen. En las filas sin ventana el globo sigue siendo lo único que informa.
    /// </summary>
    public bool HasLiveWindow =>
        LivePreviews
        && IsResource
        && IsOpen
        && Model.Resource?.LastKnownWindowHandle is { } handle
        && handle != 0;

    /// <summary>
    /// Se enseñan los tres puntos del distintivo.
    ///
    /// Dos motivos, no uno: que el recurso esté yendo a algún sitio —abriéndose o
    /// cerrándose— o que la fila lleve pulsada más de lo normal y aún no se sepa en qué va a
    /// acabar. Los dos significan lo mismo para quien mira: espera, que va.
    /// </summary>
    public bool ShowsDots => IsWorking || ShowsProgress;

    /// <summary>
    /// Hasta cuándo se le concede a un programa que aún no tenga ventana.
    ///
    /// Sin esto, la comprobación que va detrás de cada apertura mira el escritorio antes de
    /// que el programa haya pintado nada, no encuentra ventana y devuelve el distintivo a
    /// «Cerrado». El usuario ve el mismo cartel que antes de pulsar y vuelve a pulsar. Veinte
    /// segundos es de sobra para un arranque en frío de los lentos —un editor, una suite de
    /// oficina— y poco para quedarse mintiendo si la apertura falló de verdad.
    /// </summary>
    private static readonly TimeSpan OpeningGrace = TimeSpan.FromSeconds(20);

    private long _openingUntil;

    /// <summary>Se acaba de lanzar: cuenta como abriéndose aunque todavía no haya ventana.</summary>
    public bool IsOpeningExpected => Environment.TickCount64 < _openingUntil;

    /// <summary>Empieza la cuenta: el distintivo dirá «Abriendo» desde este mismo instante.</summary>
    public void BeginOpening()
    {
        _openingUntil = Environment.TickCount64 + (long)OpeningGrace.TotalMilliseconds;
        State = ResourceState.Opening;
    }

    /// <summary>Cierra la cuenta: ya se sabe qué ha pasado, para bien o para mal.</summary>
    public void EndOpening() => _openingUntil = 0;

    /// <summary>Acción que ejecutará el botón principal con el estado actual (§11).</summary>
    public ResourceAction MainAction => ResourceActionService.ActionFor(State);

    /// <summary>Icono del botón principal, acorde a lo que va a hacer (§11).</summary>
    public SymbolRegular MainActionIcon => MainAction switch
    {
        ResourceAction.Minimize => SymbolRegular.Subtract24,
        ResourceAction.Restore => SymbolRegular.ArrowMaximize24,
        ResourceAction.Repair => SymbolRegular.Warning24,
        _ => SymbolRegular.Play24,
    };

    /// <summary>Texto emergente del botón principal, para que no haya que adivinar (§11).</summary>
    public string MainActionTooltip => MainAction switch
    {
        ResourceAction.Minimize => "Minimizar",
        ResourceAction.Restore => "Restaurar y traer al frente",
        ResourceAction.Repair => "No se encuentra: pulsa para localizarlo",
        ResourceAction.None => "Operación en curso",
        _ => "Abrir",
    };

    public int Depth => Model.Depth;

    public bool HasChildren => Children.Count > 0;

    /// <summary>Cuántos elementos cuelgan de esta rama (§9).</summary>
    public int ChildCount => Children.Count;

    /// <summary>
    /// Icono Fluent correspondiente al tipo de nodo o de recurso (§6).
    ///
    /// Solo se ve cuando el shell no ha sabido dar uno real. La excepción es la página
    /// privada, que renuncia al icono del navegador a propósito para llevar este: que una
    /// página se vaya a abrir de incógnito es lo primero que hay que saber de ella, y un
    /// icono de Chrome igual que los demás no lo diría.
    /// </summary>
    public SymbolRegular Icon => Model.NodeType switch
    {
        NodeType.Session => SymbolRegular.Layer24,
        NodeType.Group => SymbolRegular.Stack24,
        NodeType.Separator => SymbolRegular.LineHorizontal120,
        NodeType.Branch => IsExpanded ? SymbolRegular.FolderOpen24 : SymbolRegular.Folder24,
        _ when Model.Resource is
            { ResourceType: ResourceType.WebPage or ResourceType.TabGroup, OpenInPrivateWindow: true }
            => SymbolRegular.EyeOff24,
        _ => IconForResource(Model.Resource?.ResourceType ?? ResourceType.None),
    };

    /// <summary>Ruta jerárquica legible, del tipo «BIM &gt; DIVINFRA &gt; OIR» (§18).</summary>
    public string BreadcrumbPath
    {
        get
        {
            var parts = new List<string>();

            for (var current = Parent; current is not null; current = current.Parent)
            {
                parts.Insert(0, current.DisplayName);
            }

            return parts.Count == 0 ? string.Empty : string.Join(" › ", parts);
        }
    }

    private static SymbolRegular IconForResource(ResourceType type) => type switch
    {
        ResourceType.WebPage => SymbolRegular.Globe24,
        ResourceType.TabGroup => SymbolRegular.Stack24,
        ResourceType.Folder => SymbolRegular.Folder24,
        ResourceType.WordDocument => SymbolRegular.DocumentText24,
        ResourceType.ExcelWorkbook => SymbolRegular.DocumentTable24,
        ResourceType.PowerPointPresentation => SymbolRegular.SlideLayout24,
        ResourceType.PdfDocument => SymbolRegular.DocumentPdf24,
        ResourceType.Application => SymbolRegular.Apps24,
        ResourceType.OpenWindow => SymbolRegular.Window24,
        ResourceType.VsCodeProject => SymbolRegular.Code24,
        ResourceType.Terminal => SymbolRegular.WindowConsole20,
        ResourceType.CustomCommand => SymbolRegular.Play24,
        _ => SymbolRegular.Document24,
    };

    partial void OnShowsProgressChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowsDots));
    }

    partial void OnIsExpandedChanged(bool value)
    {
        // El icono de carpeta abierta o cerrada depende del estado de expansión.
        OnPropertyChanged(nameof(Icon));
    }

    partial void OnDisplayNameChanged(string value)
    {
        OnPropertyChanged(nameof(BreadcrumbPath));
        OnPropertyChanged(nameof(TooltipText));
        OnPropertyChanged(nameof(DisplayLabel));
    }

    partial void OnStateChanged(ResourceState value)
    {
        OnPropertyChanged(nameof(IsBroken));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(IsAtFront));
        OnPropertyChanged(nameof(StateChipText));
        OnPropertyChanged(nameof(IsWorking));
        OnPropertyChanged(nameof(ShowsDots));
        OnPropertyChanged(nameof(HasLiveWindow));
        OnPropertyChanged(nameof(MainAction));
        OnPropertyChanged(nameof(MainActionIcon));
        OnPropertyChanged(nameof(MainActionTooltip));
    }
}
