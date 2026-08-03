using System.Runtime.InteropServices;
using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Enumera los monitores con sus coordenadas físicas y su escala real (§17). Todo lo que
/// devuelve está en píxeles físicos: convertir a unidades de WPF es responsabilidad de
/// quien dibuja, no de quien mide.
/// </summary>
public sealed class MonitorService : IMonitorService, IDisposable
{
    private readonly ILogger<MonitorService> _logger;
    private bool _disposed;

    public MonitorService(ILogger<MonitorService> logger)
    {
        _logger = logger;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    public event EventHandler? MonitorsChanged;

    public IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var monitors = new List<MonitorInfo>();

        // El delegado se mantiene vivo en una variable local durante toda la llamada:
        // EnumDisplayMonitors es síncrono, así que no hace falta anclarlo más tiempo.
        NativeMethods.MonitorEnumProc callback = (nint handle, nint hdc, ref RECT bounds, nint data) =>
        {
            var info = Describe(handle);
            if (info is not null)
            {
                monitors.Add(info);
            }

            return true;
        };

        if (!NativeMethods.EnumDisplayMonitors(nint.Zero, nint.Zero, callback, nint.Zero))
        {
            _logger.LogWarning("EnumDisplayMonitors falló; se usará solo el monitor principal.");
        }

        if (monitors.Count == 0)
        {
            // Sin monitores no se puede dibujar nada útil, pero tampoco se debe reventar:
            // se devuelve un monitor sintético con la resolución que reporte el sistema.
            monitors.Add(FallbackMonitor());
        }

        return monitors;
    }

    public MonitorInfo GetPrimaryMonitor()
    {
        var monitors = GetMonitors();
        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    public MonitorInfo GetMonitorOrPrimary(string? deviceName)
    {
        if (string.IsNullOrWhiteSpace(deviceName))
        {
            return GetPrimaryMonitor();
        }

        var monitors = GetMonitors();
        var match = monitors.FirstOrDefault(m =>
            string.Equals(m.DeviceName, deviceName, StringComparison.OrdinalIgnoreCase));

        if (match is not null)
        {
            return match;
        }

        // La pantalla configurada ya no está conectada: se degrada al principal en vez de
        // dejar el panel colgado en coordenadas que no existen.
        _logger.LogInformation(
            "El monitor {DeviceName} ya no está disponible; se usa el principal.", deviceName);

        return monitors.FirstOrDefault(m => m.IsPrimary) ?? monitors[0];
    }

    public MonitorInfo? GetMonitorFromPoint(int x, int y)
    {
        var handle = NativeMethods.MonitorFromPoint(
            new POINT { X = x, Y = y }, MonitorFlags.MONITOR_DEFAULTTONULL);

        return handle == nint.Zero ? null : Describe(handle);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _disposed = true;
    }

    private MonitorInfo? Describe(nint handle)
    {
        var info = new MONITORINFOEX
        {
            cbSize = Marshal.SizeOf<MONITORINFOEX>(),
            szDevice = string.Empty,
        };

        if (!NativeMethods.GetMonitorInfo(handle, ref info))
        {
            _logger.LogWarning("GetMonitorInfo falló para el monitor {Handle}.", handle);
            return null;
        }

        return new MonitorInfo
        {
            DeviceName = info.szDevice,
            Bounds = ToRect(info.rcMonitor),
            WorkArea = ToRect(info.rcWork),
            IsPrimary = (info.dwFlags & MonitorFlags.MONITORINFOF_PRIMARY) != 0,
            DpiScale = GetScale(handle),
        };
    }

    private double GetScale(nint handle)
    {
        // GetDpiForMonitor devuelve un HRESULT; cualquier fallo se traduce en escala 1.0,
        // que es lo peor que puede pasar: el panel se dibuja como si fuera 96 ppp.
        if (NativeMethods.GetDpiForMonitor(handle, MonitorDpiType.Effective, out var dpiX, out _) == 0
            && dpiX > 0)
        {
            return dpiX / 96.0;
        }

        _logger.LogDebug("GetDpiForMonitor no disponible para {Handle}; se asume 100 %.", handle);
        return 1.0;
    }

    private static MonitorInfo FallbackMonitor()
    {
        var width = (int)SystemParameters.PrimaryScreenWidth;
        var height = (int)SystemParameters.PrimaryScreenHeight;

        return new MonitorInfo
        {
            DeviceName = @"\\.\DISPLAY1",
            Bounds = new WindowRect(0, 0, width, height),
            WorkArea = new WindowRect(0, 0, width, height),
            IsPrimary = true,
            DpiScale = 1.0,
        };
    }

    private static WindowRect ToRect(RECT rect) =>
        new(rect.Left, rect.Top, rect.Right, rect.Bottom);

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        _logger.LogInformation("La configuración de pantallas ha cambiado.");
        MonitorsChanged?.Invoke(this, EventArgs.Empty);
    }
}
