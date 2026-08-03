namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Atajo global de teclado para mostrar u ocultar el panel (§17).</summary>
public interface IGlobalHotkeyService : IDisposable
{
    /// <summary>Combinación registrada actualmente, o <c>null</c> si no hay ninguna.</summary>
    string? RegisteredGesture { get; }

    /// <summary>
    /// Registra la combinación indicada en formato «Ctrl+Alt+Space». Devuelve <c>false</c>
    /// si el atajo ya lo tiene otra aplicación, sin lanzar excepción: perder el atajo no
    /// puede impedir que CMPROYECTOSDESK arranque.
    /// </summary>
    bool Register(nint windowHandle, string gesture);

    void Unregister();

    /// <summary>
    /// Comprueba si una combinación se puede interpretar, sin intentar registrarla. Lo usa
    /// el panel de ajustes para avisar en el momento en vez de dejar al usuario sin atajo
    /// y sin explicación.
    /// </summary>
    bool IsValidGesture(string gesture);

    event EventHandler? Pressed;
}
