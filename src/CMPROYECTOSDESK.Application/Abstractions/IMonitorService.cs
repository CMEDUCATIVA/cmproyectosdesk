using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Consulta los monitores conectados y su escala (§17, multimonitor y DPI).</summary>
public interface IMonitorService
{
    /// <summary>Todos los monitores activos, releídos en cada llamada.</summary>
    IReadOnlyList<MonitorInfo> GetMonitors();

    /// <summary>Monitor marcado como principal en Windows.</summary>
    MonitorInfo GetPrimaryMonitor();

    /// <summary>
    /// Monitor con ese nombre de dispositivo; si ya no existe (se desconectó una pantalla),
    /// devuelve el principal en vez de fallar.
    /// </summary>
    MonitorInfo GetMonitorOrPrimary(string? deviceName);

    /// <summary>Monitor que contiene el punto indicado, en píxeles físicos.</summary>
    MonitorInfo? GetMonitorFromPoint(int x, int y);

    /// <summary>Se dispara cuando cambia la configuración de pantallas (conexión, resolución, escala).</summary>
    event EventHandler? MonitorsChanged;
}
