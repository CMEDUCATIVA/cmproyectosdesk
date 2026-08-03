using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Vigila el borde de la pantalla para mostrar el panel (§17).
///
/// La implementación usa un hook global de ratón en vez de una ventana fina pegada al
/// borde: una ventana de 2 px se comería los clics de esa franja, y marcarla como
/// transparente a los clics le impediría recibir el movimiento del ratón. El hook observa
/// sin interceptar, que es justo lo que pide el requisito «no bloquear clics normales».
/// </summary>
public interface IEdgeActivationService : IDisposable
{
    bool IsRunning { get; }

    /// <summary>Fija el monitor, el borde y el grosor de la zona sensible.</summary>
    void Configure(MonitorInfo monitor, PanelEdge edge, int hotZoneWidth);

    void Start();

    void Stop();

    /// <summary>
    /// Posición actual del cursor en píxeles físicos. Permite confirmar que el puntero
    /// sigue en el borde cuando vence el retardo de apertura, sin tener que escuchar cada
    /// movimiento del ratón mientras el panel está oculto.
    /// </summary>
    ScreenPoint GetCursorPosition();

    /// <summary>El cursor acaba de entrar en la zona sensible del borde configurado.</summary>
    event EventHandler? HotZoneEntered;

    /// <summary>
    /// Posición del cursor en píxeles físicos. Sirve para decidir si el puntero sigue
    /// sobre el panel sin depender de los eventos de entrada y salida de WPF, que se
    /// pierden cuando otra ventana captura el ratón.
    /// </summary>
    event EventHandler<ScreenPoint>? CursorMoved;
}
