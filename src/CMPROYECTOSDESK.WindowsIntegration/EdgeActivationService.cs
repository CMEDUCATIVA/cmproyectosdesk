using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Detecta que el cursor toca el borde de la pantalla mediante un hook global de ratón
/// de bajo nivel (§17).
///
/// El hook se instala desde el hilo de interfaz, así que el sistema invoca la devolución
/// de llamada en ese mismo hilo a través de su bucle de mensajes: no hace falta ordenar
/// nada entre hilos. A cambio, el trabajo dentro de la devolución tiene que ser mínimo —
/// si tarda, Windows lo expulsa y el ratón se nota pesado en todo el escritorio—, por eso
/// aquí solo se comparan dos enteros y se publica un evento.
/// </summary>
public sealed unsafe class EdgeActivationService : IEdgeActivationService
{
    /// <summary>Intervalo mínimo entre notificaciones de movimiento, en milisegundos.</summary>
    private const long MoveThrottleMs = 15;

    private readonly ILogger<EdgeActivationService> _logger;

    // El delegado se guarda en un campo porque el sistema conserva un puntero a él: si el
    // recolector se lo lleva, el proceso se cae con una violación de acceso.
    private readonly NativeMethods.LowLevelMouseProc _callback;

    private nint _hook;
    private bool _disposed;

    private int _zoneLeft;
    private int _zoneRight;
    private int _zoneTop;
    private int _zoneBottom;
    private bool _configured;
    private bool _insideZone;
    private long _lastMoveTick;

    public EdgeActivationService(ILogger<EdgeActivationService> logger)
    {
        _logger = logger;
        _callback = HookProc;
    }

    public bool IsRunning => _hook != nint.Zero;

    public event EventHandler? HotZoneEntered;

    public event EventHandler<ScreenPoint>? CursorMoved;

    public void Configure(MonitorInfo monitor, PanelEdge edge, int hotZoneWidth)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        // La zona sensible se calcula sobre los límites del monitor elegido, no sobre el
        // escritorio virtual: con dos pantallas en horizontal, el borde izquierdo de la
        // derecha no es un borde real y el cursor lo cruza sin detenerse.
        var width = Math.Clamp(hotZoneWidth, 1, 64);
        var bounds = monitor.Bounds;

        _zoneTop = bounds.Top;
        _zoneBottom = bounds.Bottom;

        if (edge == PanelEdge.Left)
        {
            _zoneLeft = bounds.Left;
            _zoneRight = bounds.Left + width;
        }
        else
        {
            _zoneLeft = bounds.Right - width;
            _zoneRight = bounds.Right;
        }

        _configured = true;
        _insideZone = false;

        _logger.LogDebug(
            "Zona sensible en {Device}: X {Left}-{Right}, Y {Top}-{Bottom}.",
            monitor.DeviceName, _zoneLeft, _zoneRight, _zoneTop, _zoneBottom);
    }

    public void Start()
    {
        if (IsRunning || _disposed)
        {
            return;
        }

        if (!_configured)
        {
            _logger.LogWarning("Se pidió iniciar la activación por borde sin configurarla antes.");
            return;
        }

        // Los hooks de bajo nivel no necesitan que el módulo sea una DLL nativa: basta con
        // el handle del módulo actual y el hilo 0 para que sea global.
        var module = NativeMethods.GetModuleHandle(null);
        _hook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _callback, module, 0);

        if (_hook == nint.Zero)
        {
            _logger.LogError(
                "No se pudo instalar el hook de ratón (error {Error}). El panel seguirá disponible con el atajo global.",
                Marshal.GetLastWin32Error());
            return;
        }

        _logger.LogInformation("Activación por borde iniciada.");
    }

    public void Stop()
    {
        if (!IsRunning)
        {
            return;
        }

        if (!NativeMethods.UnhookWindowsHookEx(_hook))
        {
            _logger.LogWarning("UnhookWindowsHookEx falló (error {Error}).", Marshal.GetLastWin32Error());
        }

        _hook = nint.Zero;
        _insideZone = false;
        _logger.LogInformation("Activación por borde detenida.");
    }

    public ScreenPoint GetCursorPosition() =>
        NativeMethods.GetCursorPos(out var point)
            ? new ScreenPoint(point.X, point.Y)
            : default;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Stop();
        _disposed = true;
    }

    private nint HookProc(int code, nint wParam, nint lParam)
    {
        // code < 0 obliga a ceder el paso sin mirar el contenido, según el contrato de Win32.
        if (code < 0 || (int)wParam != WindowMessages.WM_MOUSEMOVE)
        {
            return NativeMethods.CallNextHookEx(_hook, code, wParam, lParam);
        }

        try
        {
            // Lectura directa del puntero: marshalar la estructura en cada movimiento del
            // ratón generaría basura constante para leer dos enteros.
            var data = (MSLLHOOKSTRUCT*)lParam;
            var x = data->pt.X;
            var y = data->pt.Y;

            var inside = x >= _zoneLeft && x < _zoneRight && y >= _zoneTop && y < _zoneBottom;
            if (inside && !_insideZone)
            {
                _insideZone = true;
                HotZoneEntered?.Invoke(this, EventArgs.Empty);
            }
            else if (!inside && _insideZone)
            {
                _insideZone = false;
            }

            var now = Environment.TickCount64;
            if (now - _lastMoveTick >= MoveThrottleMs)
            {
                _lastMoveTick = now;
                CursorMoved?.Invoke(this, new ScreenPoint(x, y));
            }
        }
        catch (Exception ex)
        {
            // Una excepción que escape de aquí se propagaría al bucle de mensajes del
            // sistema. Se registra y se sigue: el hook nunca debe tumbar la aplicación.
            _logger.LogError(ex, "Error en el hook de ratón.");
        }

        return NativeMethods.CallNextHookEx(_hook, code, wParam, lParam);
    }
}
