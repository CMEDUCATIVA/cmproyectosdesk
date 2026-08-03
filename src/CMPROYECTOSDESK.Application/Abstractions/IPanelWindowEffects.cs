using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Ajustes nativos de la ventana del panel que WPF no puede hacer por sí solo (§3).
/// </summary>
public interface IPanelWindowEffects
{
    /// <summary>
    /// Convierte la ventana en ventana de herramientas: deja de aparecer en Alt+Tab y en
    /// la barra de tareas, que es lo que se espera de un panel acoplado al borde.
    /// </summary>
    void ApplyToolWindowStyle(nint windowHandle);

    /// <summary>
    /// Intenta aplicar el fondo acrílico. Devuelve <c>false</c> cuando no está disponible
    /// —Windows sin soporte, transparencia desactivada o contraste alto—, y en ese caso la
    /// vista debe pintar un fondo sólido (§3 exige un repliegue sin errores).
    /// </summary>
    bool TryApplyAcrylicBackdrop(nint windowHandle, ThemeSnapshot theme);

    /// <summary>
    /// Redondea las esquinas recortando la región de la ventana. En Windows 11 se podría
    /// usar el atributo de DWM, pero el recorte funciona igual en las dos versiones.
    /// </summary>
    void ApplyRoundedCorners(nint windowHandle, int widthPx, int heightPx, int radiusPx);

    /// <summary>
    /// Elimina el recorte de esquinas y devuelve la ventana a su forma rectangular.
    ///
    /// Se usa mientras el usuario arrastra el ancho: reconstruir la región en cada paso y
    /// repintar el marco entero cuesta cerca de una cuarta parte del tiempo de cada
    /// fotograma, para redondear unas esquinas que en pleno movimiento nadie mira.
    /// </summary>
    void ClearRoundedCorners(nint windowHandle);

    /// <summary>Coloca la ventana en coordenadas físicas, sin activarla ni robar el foco.</summary>
    void PlaceWindow(nint windowHandle, WindowRect physicalBounds, bool topMost);

    /// <summary>
    /// Deja la ventana como una lámina: el ratón la atraviesa y nunca recibe el foco.
    ///
    /// Es lo que necesita el resaltado que señala una ventana: tiene que verse por encima
    /// de todo sin interceptar ni un clic, porque si no, al pulsar para elegir se estaría
    /// pulsando sobre el marco en vez de sobre la ventana señalada.
    /// </summary>
    void ApplyClickThrough(nint windowHandle);
}
