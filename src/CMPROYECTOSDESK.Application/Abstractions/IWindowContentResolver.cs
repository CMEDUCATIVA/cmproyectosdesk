using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Qué resultó ser la ventana señalada.</summary>
public enum PickedContentKind
{
    /// <summary>La ventana en sí: el trabajo no vive en un archivo ni en una dirección.</summary>
    Window,

    /// <summary>Una página web: la que estaba a la vista en el navegador.</summary>
    WebPage,

    /// <summary>Una carpeta: la que mostraba esa ventana del Explorador.</summary>
    Folder,
}

/// <summary>
/// Lo que representa una ventana señalada.
/// </summary>
/// <param name="Kind">De qué se trata.</param>
/// <param name="Target">
/// La dirección o la ruta cuando las hay. En una ventana a secas es <c>null</c>.
/// </param>
/// <param name="IsPrivate">
/// La página venía de una ventana de incógnito o InPrivate.
///
/// Hay que anotarlo al vincular porque después no se puede deducir: una dirección no dice
/// en qué clase de ventana estaba, y reabrir en normal lo que se guardó en incógnito manda
/// a una sesión con la identidad del usuario justo donde se pedía no tenerla.
/// </param>
/// <param name="TabCount">
/// Cuántas pestañas tiene la ventana del navegador. Uno o cero cuando no viene al caso.
/// Es lo que decide si hay algo que preguntar: con una sola pestaña, «la página o el grupo»
/// es la misma cosa dos veces.
/// </param>
public readonly record struct PickedContent(
    PickedContentKind Kind, string? Target, bool IsPrivate = false, int TabCount = 0);

/// <summary>
/// Averigua qué hay realmente dentro de la ventana que el usuario ha señalado.
///
/// Señalar una ventana del Explorador y guardar «explorer.exe» sería inútil: mañana esa
/// ventana no existe y el vínculo no lleva a la carpeta que interesaba. Lo mismo con el
/// navegador. Cuando se puede saber qué contiene la ventana, se vincula **eso** —la página,
/// la carpeta— porque es lo que sobrevive al reinicio; cuando no, se vincula la ventana.
/// </summary>
public interface IWindowContentResolver
{
    PickedContent Resolve(WindowReference window);

    /// <summary>
    /// Lee la dirección de **todas** las pestañas de una ventana de navegador.
    ///
    /// Es caro y se nota: no hay forma de preguntarle a un navegador por las direcciones de
    /// sus pestañas sin instalar una extensión, así que hay que pasar por ellas —seleccionar
    /// cada una y leer la barra— y dejar al final la que estaba. El usuario ve el navegador
    /// desfilar. Por eso no se hace nunca por iniciativa propia: solo cuando alguien ha
    /// dicho expresamente que quiere el grupo entero.
    /// </summary>
    IReadOnlyList<string> ReadAllTabs(WindowReference window);

    /// <summary>
    /// Cuántas pestañas se leen como máximo de una ventana. Se expone porque quien pregunta
    /// al usuario tiene que poder decírselo antes de que decida.
    /// </summary>
    int MaxTabsPerGroup { get; }
}
