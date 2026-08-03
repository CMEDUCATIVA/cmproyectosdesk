namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Preferencias del usuario (§2, §17, §24). Se guardan como pares clave/valor en la
/// tabla Settings, así que añadir una opción nueva no requiere migrar la base de datos.
/// </summary>
public sealed class ApplicationSettings
{
    // ---- Panel (§2) ----

    public PanelEdge Edge { get; set; } = PanelEdge.Left;

    /// <summary>Monitor donde vive el panel. <c>null</c> = monitor principal.</summary>
    public string? MonitorDeviceName { get; set; }

    public double PanelWidth { get; set; } = 320;

    public PanelMode Mode { get; set; } = PanelMode.Auto;

    // ---- Activación por borde (§17) ----

    /// <summary>Anchura en píxeles de la zona sensible del borde. Rango admitido: 2 a 10.</summary>
    public int HotZoneWidth { get; set; } = 4;

    /// <summary>
    /// Tiempo que el cursor debe permanecer en el borde antes de mostrar el panel. Lo justo
    /// para no dispararse cuando el ratón solo pasa de largo camino de otra cosa.
    /// </summary>
    public int ShowDelayMs { get; set; } = 50;

    /// <summary>
    /// Tiempo que espera el panel tras salir el cursor antes de ocultarse. Corto, pero no
    /// cero: un rebote del ratón en el borde no debe cerrar el panel de golpe.
    /// </summary>
    public int HideDelayMs { get; set; } = 200;

    public int AnimationMs { get; set; } = 110;

    /// <summary>
    /// Si es <c>false</c>, no se instala el hook de ratón y el panel solo se abre con el
    /// atajo global. Útil para quien prefiera no tener hooks globales activos.
    /// </summary>
    public bool EdgeActivationEnabled { get; set; } = true;

    /// <summary>Atajo global en formato "Ctrl+Alt+Space".</summary>
    public string Hotkey { get; set; } = "Ctrl+Alt+Space";

    /// <summary>
    /// Enseñar la vista previa en vivo al pasar el ratón por una fila con ventana abierta
    /// (§16). Se puede apagar: hay quien no quiere que aparezca nada al mover el ratón.
    /// </summary>
    public bool ShowLiveThumbnails { get; set; } = true;

    /// <summary>
    /// Lo que hay que quedarse sobre una fila para que salga su vista previa.
    ///
    /// Cuatrocientos milisegundos es lo que usa la barra de tareas de Windows, y por buenas
    /// razones: menos, y aparece al pasar de largo camino de otra fila.
    /// </summary>
    public int ThumbnailDelayMs { get; set; } = 400;

    // ---- Entorno común de datos ----

    /// <summary>
    /// Página del entorno común de datos. Es la que se abre al pulsar la rama del mismo
    /// nombre, y de la que cuelgan los menús de CMPROYECTOSBIM.
    /// </summary>
    public string EnvironmentUrl { get; set; } = "https://cmproyectos.cmeducativa.es/";

    /// <summary>
    /// Identificador del proyecto cuyo sidebar se refleja en el panel, tal y como aparece
    /// en la dirección: en <c>…/projects/cmeducativa-1/…</c> el identificador es
    /// <c>cmeducativa-1</c>.
    ///
    /// Vacío significa que aún no se ha elegido proyecto, y entonces no se pueden construir
    /// las direcciones de los módulos: en OpenProject cada módulo vive dentro de un
    /// proyecto concreto.
    /// </summary>
    public string EnvironmentProject { get; set; } = string.Empty;

    // ---- Apariencia (§3) ----

    /// <summary>
    /// El usuario ha elegido sus propios colores en vez de seguir el tema de Windows.
    /// Mientras sea <c>false</c>, CMPROYECTOSDESK se adapta solo al modo claro u oscuro del sistema.
    /// </summary>
    public bool UseCustomColors { get; set; }

    /// <summary>Color de la cabecera y del pie del panel, en formato #AARRGGBB.</summary>
    public string HeaderColor { get; set; } = "#FF161616";

    /// <summary>Color del cuerpo, donde vive el árbol.</summary>
    public string BodyColor { get; set; } = "#FF0D0D0D";

    /// <summary>Color del texto.</summary>
    public string TextColor { get; set; } = "#FFF2F2F2";

    /// <summary>
    /// Color de énfasis para la selección y los destinos de arrastre. Vacío significa usar
    /// el color de énfasis que el usuario tenga configurado en Windows.
    /// </summary>
    public string AccentColorOverride { get; set; } = string.Empty;

    /// <summary>
    /// Opacidad del panel, de 60 a 100. Por debajo de 100 se deja ver el desenfoque de lo
    /// que hay detrás; a 100 el color es exactamente el elegido, sin mezcla ninguna.
    /// </summary>
    public int PanelOpacityPercent { get; set; } = 97;

    // ---- Arranque (§24) ----

    public bool StartWithWindows { get; set; }

    public StartupPolicy StartupPolicy { get; set; } = StartupPolicy.PanelOnly;

    // ---- Comportamiento general ----

    /// <summary>Política por defecto al abrir un recurso que ya está abierto (§13).</summary>
    public OpenBehavior DefaultOpenBehavior { get; set; } = OpenBehavior.BringToFront;

    /// <summary>
    /// Permite el cierre forzado de procesos. Desactivado por defecto y con confirmación
    /// explícita en cada uso (§20).
    /// </summary>
    public bool AllowForceClose { get; set; }

    /// <summary>Segundos que se espera a que una aplicación responda a WM_CLOSE (§20).</summary>
    public int GracefulCloseTimeoutSeconds { get; set; } = 8;

    /// <summary>
    /// Cada cuántos minutos se guarda de fondo lo aprendido de los programas vinculados.
    /// Cero lo desactiva.
    ///
    /// No es el mecanismo principal: lo que se aprende se guarda en cuanto el programa se
    /// cierra, que es cuando el dato pasa a ser irrecuperable. Esto es la red de seguridad
    /// para cuando el panel no llega a enterarse de ese cierre —un cuelgue, un corte de luz,
    /// un proceso matado—, y por eso media hora es un valor razonable: más a menudo no
    /// protege de nada más.
    /// </summary>
    public int AutoSaveMinutes { get; set; } = 30;

    /// <summary>
    /// Convertir los vínculos de ventana en guardados en cuanto se sepa qué tienen dentro.
    ///
    /// Es lo que impide que un vínculo se pierda: una ventana vinculada depende de que la
    /// ventana exista, y un guardado apunta a una ruta real que sigue ahí mañana. Se pregunta
    /// una vez, la primera vez que se vincula una ventana, y a partir de ahí manda esto.
    /// </summary>
    public bool ConvertLinksToSaved { get; set; } = true;

    /// <summary>Si ya se preguntó por lo anterior. Preguntar dos veces lo mismo es ruido.</summary>
    public bool ConvertLinksAsked { get; set; }
}
