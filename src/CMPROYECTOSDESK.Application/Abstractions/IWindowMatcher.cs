using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Vuelve a encontrar la ventana de un recurso guardado (§10).
///
/// El handle que se guardó al vincular deja de ser válido en cuanto la aplicación se
/// cierra y se vuelve a abrir: Windows reutiliza los identificadores, así que confiar en él
/// sin comprobar llevaría a manipular la ventana equivocada. Por eso el handle guardado es
/// solo el primer candidato, y siempre se verifica contra el proceso al que pertenece.
/// </summary>
public interface IWindowMatcher
{
    /// <summary>
    /// Busca la ventana que corresponde al recurso. Devuelve <c>null</c> si no hay ninguna
    /// candidata razonable, lo que significa que el recurso está cerrado o desvinculado.
    /// </summary>
    /// <param name="windows">
    /// Fotografía de las ventanas abiertas. Cuando se van a comprobar varios recursos
    /// seguidos hay que tomarla **una sola vez** y pasarla a todos.
    ///
    /// No es una optimización: es corrección. Cada barrido devuelve el escritorio en un
    /// instante distinto, y el orden de profundidad cambia entre uno y otro. Si cada
    /// recurso mirase su propia fotografía, dos filas del mismo programa podrían decidir
    /// cosas distintas en la misma pasada y sus iconos bailarían. Con <c>null</c> se toma
    /// una fotografía nueva, que es lo correcto para una comprobación suelta.
    /// </param>
    OpenResourceMatch? Match(WorkspaceResource resource, IReadOnlyList<WindowReference>? windows = null);
}
