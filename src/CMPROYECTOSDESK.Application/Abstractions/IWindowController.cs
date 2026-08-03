using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Manipula ventanas ajenas (§11, §20).</summary>
public interface IWindowController
{
    /// <summary>La ventana sigue existiendo.</summary>
    bool Exists(nint windowHandle);

    bool IsMinimized(nint windowHandle);

    /// <summary>
    /// Restaura la ventana si estaba minimizada y la pone en primer plano. Devuelve
    /// <c>false</c> si Windows lo impide, cosa que ocurre con procesos elevados cuando
    /// CMPROYECTOSDESK no lo está.
    /// </summary>
    bool BringToFront(nint windowHandle);

    bool Minimize(nint windowHandle);

    /// <summary>
    /// Pide el cierre normal de la ventana y espera a que ocurra (§20).
    ///
    /// Nunca mata el proceso: envía la misma petición que pulsar la equis, de modo que la
    /// aplicación puede mostrar su diálogo de «¿guardar cambios?» y el usuario decidir. Si
    /// al agotarse la espera la ventana sigue viva, se informa de ello en vez de insistir.
    /// </summary>
    Task<CloseOutcome> CloseGracefullyAsync(
        nint windowHandle, TimeSpan timeout, CancellationToken cancellationToken = default);

    /// <summary>
    /// Termina el proceso por la fuerza. Solo debe llamarse con el permiso explícito del
    /// usuario: cualquier cambio sin guardar se pierde (§20).
    /// </summary>
    bool ForceClose(int processId);

    /// <summary>Captura posición, tamaño y estado para poder restaurarlos después (§21).</summary>
    WindowLayout? CaptureLayout(nint windowHandle);

    /// <summary>
    /// Devuelve la ventana a una posición guardada, reescalando si la pantalla ha cambiado
    /// de escala desde que se capturó.
    /// </summary>
    bool ApplyLayout(nint windowHandle, WindowLayout layout, double currentDpiScale);
}

/// <summary>Resultado de pedir el cierre de una ventana (§20).</summary>
public enum CloseOutcome
{
    /// <summary>La ventana se cerró.</summary>
    Closed,

    /// <summary>Ya no existía cuando se intentó.</summary>
    AlreadyGone,

    /// <summary>
    /// Sigue abierta al agotarse la espera. Lo habitual es que haya un diálogo de guardado
    /// esperando respuesta del usuario.
    /// </summary>
    StillOpen,

    /// <summary>Windows no permitió la operación, típicamente por privilegios.</summary>
    Denied,
}
