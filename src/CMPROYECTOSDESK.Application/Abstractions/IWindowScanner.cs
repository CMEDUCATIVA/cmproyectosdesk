using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Enumera las ventanas reales del escritorio (§16).</summary>
public interface IWindowScanner
{
    /// <summary>
    /// Ventanas que tiene sentido ofrecer al usuario, ya filtradas y en orden de
    /// profundidad: la primera es la que está más al frente.
    /// </summary>
    IReadOnlyList<WindowReference> GetWindows();

    /// <summary>Vuelve a leer los datos de una ventana concreta, o <c>null</c> si ya no existe.</summary>
    WindowReference? Describe(nint windowHandle);

    /// <summary>
    /// La ventana es de las que el usuario reconocería, con el mismo criterio que
    /// <see cref="GetWindows"/>.
    ///
    /// Hace falta aparte porque al señalar con el ratón se parte de una ventana concreta y
    /// no de la lista completa: bajo el cursor hay barras de tareas, superficies invisibles
    /// y el propio escritorio, y resaltarlos como si fueran candidatos sería engañoso.
    /// </summary>
    bool IsPickable(nint windowHandle);
}

/// <summary>
/// Señalar una ventana con el ratón para vincularla (§16).
///
/// Windows no permite arrastrar una ventana hasta el panel —no hay ningún formato de
/// arrastre que transporte ventanas—, así que el gesto va al revés: se arrastra desde el
/// panel hasta la ventana. Mientras dura, cada ventana que se pisa se resalta, y al soltar
/// queda elegida.
/// </summary>
public interface IWindowPicker
{
    /// <summary>Cambia la ventana apuntada. <c>null</c> cuando bajo el cursor no hay ninguna válida.</summary>
    event EventHandler<WindowReference?>? TargetChanged;

    /// <summary>Hay una elección en curso.</summary>
    bool IsPicking { get; }

    /// <summary>
    /// Empieza a señalar. Termina cuando el usuario pulsa sobre una ventana —devuelve esa—
    /// o cuando cancela con Escape o con el botón derecho, y entonces devuelve <c>null</c>.
    /// </summary>
    Task<WindowReference?> PickAsync();

    /// <summary>Cancela desde fuera, por ejemplo al cerrarse el panel.</summary>
    void Cancel();
}
