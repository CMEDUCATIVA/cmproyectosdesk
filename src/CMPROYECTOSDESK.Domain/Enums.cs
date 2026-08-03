namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Papel especial de un nodo dentro del panel. Los nodos con papel no se pueden quitar ni
/// anidar, pero cada uno se comporta de forma distinta y por eso no basta con una bandera.
/// </summary>
public enum NodeRole
{
    /// <summary>Un nodo normal del usuario.</summary>
    None = 0,

    /// <summary>Columna del tablero: Nuevo, En proceso o Completado. Solo admite recursos.</summary>
    BoardColumn = 1,

    /// <summary>
    /// Raíz del entorno común de datos. Encabeza el panel, no muestra icono ni botones, y
    /// al pulsarla despliega los menús y abre la página del entorno.
    /// </summary>
    EnvironmentRoot = 2,

    /// <summary>
    /// El kanban: la tarjeta que envuelve a las tres columnas del tablero.
    ///
    /// Existe para poder dibujarlas como un bloque y no como tres ramas sueltas entre las
    /// carpetas del usuario. Va siempre al final del panel, no se mueve, no se quita, y
    /// dentro solo caben columnas.
    /// </summary>
    BoardGroup = 3,
}

/// <summary>Naturaleza de un nodo dentro del árbol (§5, §6).</summary>
public enum NodeType
{
    /// <summary>Rama o carpeta lógica: agrupa hijos y puede actuar como espacio de trabajo.</summary>
    Branch = 0,

    /// <summary>Nodo hoja que apunta a un recurso concreto.</summary>
    Resource = 1,

    /// <summary>Separador visual sin comportamiento.</summary>
    Separator = 2,

    /// <summary>Rama marcada como sesión de trabajo completa.</summary>
    Session = 3,

    /// <summary>Agrupación de recursos que se abren y cierran en bloque.</summary>
    Group = 4,
}

/// <summary>Tipo de recurso al que apunta un nodo (§6).</summary>
public enum ResourceType
{
    None = 0,
    WebPage = 1,
    Folder = 2,
    WordDocument = 3,
    ExcelWorkbook = 4,
    PowerPointPresentation = 5,
    PdfDocument = 6,
    GenericFile = 7,
    Application = 8,
    OpenWindow = 9,
    VsCodeProject = 10,
    Terminal = 11,
    CustomCommand = 12,

    /// <summary>
    /// Una ventana de navegador entera: todas sus pestañas vinculadas como una sola cosa.
    ///
    /// Se abre en una única ventana con todas ellas dentro, que es lo que se espera de un
    /// grupo. Guardarlas como páginas sueltas abriría una ventana por pestaña.
    /// </summary>
    TabGroup = 13,
}

/// <summary>Estado real de un recurso, comprobado contra el sistema (§10).</summary>
public enum ResourceState
{
    /// <summary>El recurso está abierto y su ventana es visible.</summary>
    Active = 0,

    /// <summary>La ventana existe pero está minimizada.</summary>
    Minimized = 1,

    /// <summary>No hay ninguna ventana ni proceso vinculado.</summary>
    Closed = 2,

    /// <summary>Rama con solo una parte de sus hijos activos.</summary>
    PartiallyActive = 3,

    /// <summary>Se solicitó la apertura y aún no se ha localizado la ventana.</summary>
    Opening = 4,

    /// <summary>Se solicitó el cierre y aún no ha terminado.</summary>
    Closing = 5,

    /// <summary>La ruta o el destino ya no existe.</summary>
    NotFound = 6,

    /// <summary>La última operación falló (permisos, proceso elevado, error del shell).</summary>
    Error = 7,

    /// <summary>La ventana que estaba vinculada desapareció y no se ha podido re-vincular.</summary>
    Unlinked = 8,
}

/// <summary>Qué hacer cuando el recurso ya está abierto (§13).</summary>
public enum OpenBehavior
{
    /// <summary>Localizar la ventana existente y traerla al frente.</summary>
    BringToFront = 0,

    /// <summary>Abrir siempre una instancia nueva.</summary>
    NewInstance = 1,

    /// <summary>Preguntar al usuario en cada caso.</summary>
    Ask = 2,
}

/// <summary>Qué hacer al desactivar un recurso (§11, §20).</summary>
public enum CloseBehavior
{
    /// <summary>Solicitar cierre normal con WM_CLOSE, respetando los diálogos de guardado.</summary>
    Graceful = 0,

    /// <summary>No cerrar nunca: solo minimizar.</summary>
    MinimizeOnly = 1,

    /// <summary>Preguntar al usuario.</summary>
    Ask = 2,
}

/// <summary>Borde de la pantalla donde vive el panel (§2).</summary>
public enum PanelEdge
{
    Left = 0,
    Right = 1,
}

/// <summary>Comportamiento de visibilidad del panel (§2).</summary>
public enum PanelMode
{
    /// <summary>Aparece al tocar el borde y se oculta al salir el cursor.</summary>
    Auto = 0,

    /// <summary>Permanece siempre visible.</summary>
    Pinned = 1,

    /// <summary>Solo aparece con el atajo global; el borde no lo activa.</summary>
    Floating = 2,
}

/// <summary>Qué hacer al iniciar sesión en Windows (§24).</summary>
public enum StartupPolicy
{
    /// <summary>Mostrar solo el panel, sin abrir recursos.</summary>
    PanelOnly = 0,

    /// <summary>Reabrir los recursos que estaban activos al cerrar.</summary>
    RestoreActiveResources = 1,

    /// <summary>No restaurar nada.</summary>
    RestoreNothing = 2,

    /// <summary>Preguntar al usuario en el arranque.</summary>
    Ask = 3,
}

/// <summary>Estado de la ventana guardado en el diseño (§21, tabla WindowLayouts).</summary>
public enum WindowVisualState
{
    Normal = 0,
    Minimized = 1,
    Maximized = 2,
}
