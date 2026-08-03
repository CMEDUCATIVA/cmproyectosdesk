namespace CMPROYECTOSDESK.Domain;

/// <summary>Monitor del sistema tal y como lo ve CMPROYECTOSDESK (§17, multimonitor).</summary>
public sealed record MonitorInfo
{
    /// <summary>Nombre del dispositivo, por ejemplo <c>\\.\DISPLAY1</c>.</summary>
    public required string DeviceName { get; init; }

    /// <summary>Rectángulo completo del monitor en el escritorio virtual, en píxeles físicos.</summary>
    public required WindowRect Bounds { get; init; }

    /// <summary>Área utilizable: descuenta la barra de tareas y otras barras acopladas (§17).</summary>
    public required WindowRect WorkArea { get; init; }

    public required bool IsPrimary { get; init; }

    /// <summary>Escala efectiva del monitor: 1.0 = 100 %, 1.5 = 150 % (§3).</summary>
    public required double DpiScale { get; init; }
}
