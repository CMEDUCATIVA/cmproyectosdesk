namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Datos de origen de un recurso (§6, §21 tabla Resources). Sobrevive al cierre de la
/// aplicación asociada: es lo que permite reconstruir el recurso más adelante.
/// </summary>
public sealed class WorkspaceResource
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid NodeId { get; set; }

    public ResourceType ResourceType { get; set; }

    /// <summary>Ruta absoluta a un archivo o carpeta.</summary>
    public string? Path { get; set; }

    /// <summary>URL de la página web.</summary>
    public string? Url { get; set; }

    /// <summary>
    /// Direcciones de un grupo de pestañas (§14).
    ///
    /// Solo la usan los recursos de tipo <see cref="ResourceType.TabGroup"/>: una ventana de
    /// navegador vinculada entera, con todo lo que tenía abierto. La primera es también la
    /// que va en <see cref="Url"/>, para que el resto del programa —el estado, la búsqueda,
    /// la detección de duplicados— pueda tratar el grupo como una página cualquiera sin
    /// saber nada de grupos.
    /// </summary>
    public List<string> TabUrls { get; set; } = [];

    /// <summary>Ejecutable a lanzar (aplicaciones, comandos, navegador forzado).</summary>
    public string? ExecutablePath { get; set; }

    public string? Arguments { get; set; }

    public string? WorkingDirectory { get; set; }

    /// <summary>Aplicación preferida para abrir el archivo, o navegador preferido para una URL.</summary>
    public string? PreferredApplication { get; set; }

    /// <summary>Perfil del navegador (§14). Por ejemplo <c>Default</c> o <c>Profile 2</c>.</summary>
    public string? BrowserProfile { get; set; }

    /// <summary>Abrir la página en modo aplicación, sin barra de direcciones (§14).</summary>
    public bool OpenInAppMode { get; set; }

    /// <summary>Abrir la página en una ventana privada o de incógnito (§14).</summary>
    public bool OpenInPrivateWindow { get; set; }

    public OpenBehavior OpenBehavior { get; set; } = OpenBehavior.BringToFront;

    public CloseBehavior CloseBehavior { get; set; } = CloseBehavior.Graceful;

    /// <summary>
    /// Último handle conocido. Es una pista, nunca una verdad: siempre se revalida
    /// contra el sistema antes de usarlo (§10).
    /// </summary>
    public long? LastKnownWindowHandle { get; set; }

    public int? LastKnownProcessId { get; set; }

    /// <summary>Nombre del proceso de la última vinculación, usado para re-vincular tras reabrir.</summary>
    public string? LastKnownProcessName { get; set; }

    /// <summary>Título original de la ventana vinculada, usado como pista de coincidencia.</summary>
    public string? LastKnownWindowTitle { get; set; }

    /// <summary>
    /// Línea de órdenes con la que estaba arrancado el programa la última vez que se le vio
    /// vivo. Es lo que separa «abre Word» de «abre Word con este documento».
    ///
    /// Se aprende mirando el proceso mientras existe, porque en cuanto se cierra ya no hay a
    /// quién preguntar. Va aparte de <see cref="Arguments"/> a propósito: aquello es lo que
    /// el usuario ha decidido pasarle al programa y manda sobre esto; esto es solo lo que se
    /// observó, y se usa cuando no hay nada decidido.
    /// </summary>
    public string? LastCommandLine { get; set; }

    /// <summary>Carpeta de trabajo observada en el proceso, por la misma razón.</summary>
    public string? LastWorkingDirectory { get; set; }

    public DateTimeOffset? LastOpenedAt { get; set; }

    public DateTimeOffset? LastClosedAt { get; set; }
}
