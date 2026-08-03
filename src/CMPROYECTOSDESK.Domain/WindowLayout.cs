namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Posición guardada de la ventana de un recurso (§21, tabla WindowLayouts). Permite
/// devolver la ventana a su monitor, tamaño y estado al restaurarla (§11).
/// </summary>
public sealed class WindowLayout
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public Guid ResourceId { get; set; }

    /// <summary>Nombre del dispositivo del monitor (\\.\DISPLAY1…). Si ya no existe, se ignora.</summary>
    public string? MonitorId { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public WindowVisualState WindowState { get; set; } = WindowVisualState.Normal;

    /// <summary>
    /// Escala DPI con la que se capturó la posición. Si al restaurar la escala es otra,
    /// las coordenadas se reescalan antes de aplicarlas.
    /// </summary>
    public double DpiScale { get; set; } = 1.0;
}
