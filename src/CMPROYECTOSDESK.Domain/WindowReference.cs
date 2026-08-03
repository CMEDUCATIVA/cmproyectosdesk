namespace CMPROYECTOSDESK.Domain;

/// <summary>
/// Fotografía de una ventana real del sistema tal y como la devuelve el escáner (§16).
/// Es un valor inmutable: se descarta y se vuelve a leer, nunca se cachea como verdad.
/// </summary>
public sealed record WindowReference
{
    public required nint Handle { get; init; }

    public required string Title { get; init; }

    public required string ClassName { get; init; }

    public required int ProcessId { get; init; }

    public required string ProcessName { get; init; }

    /// <summary>Ruta del ejecutable. Vacía si el proceso no permite consultarla.</summary>
    public string? ExecutablePath { get; init; }

    public bool IsVisible { get; init; }

    public bool IsMinimized { get; init; }

    public bool IsMaximized { get; init; }

    /// <summary>Rectángulo real de la ventana, en píxeles físicos.</summary>
    public WindowRect Bounds { get; init; }

    /// <summary>Nombre del dispositivo del monitor que contiene la ventana (\\.\DISPLAY1…).</summary>
    public string? MonitorDeviceName { get; init; }

    /// <summary>Posición en el orden Z: 0 es la ventana más al frente.</summary>
    public int ZOrder { get; init; }

    /// <summary>
    /// La ventana pertenece a un proceso con más privilegios que CMPROYECTOSDESK, así que UIPI
    /// impide controlarla sin elevar (§restricción conocida).
    /// </summary>
    public bool IsElevated { get; init; }
}

/// <summary>Rectángulo en píxeles físicos de pantalla.</summary>
public readonly record struct WindowRect(int Left, int Top, int Right, int Bottom)
{
    public int Width => Right - Left;

    public int Height => Bottom - Top;
}
