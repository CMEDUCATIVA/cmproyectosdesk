using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Operaciones sobre ventanas de otras aplicaciones (§11).
///
/// Nada de lo que hay aquí fuerza nada: si Windows se niega a ceder el primer plano
/// —típicamente porque la ventana pertenece a un proceso elevado y CMPROYECTOSDESK no lo está—, se
/// devuelve <c>false</c> y quien llama decide qué contarle al usuario. Fingir éxito sería
/// peor que reconocer el límite.
/// </summary>
public sealed class WindowControlService : IWindowController
{
    private readonly IMonitorService _monitors;
    private readonly ILogger<WindowControlService> _logger;

    public WindowControlService(IMonitorService monitors, ILogger<WindowControlService> logger)
    {
        _monitors = monitors;
        _logger = logger;
    }

    public bool Exists(nint windowHandle) =>
        windowHandle != nint.Zero && NativeMethods.IsWindow(windowHandle);

    public bool IsMinimized(nint windowHandle) =>
        Exists(windowHandle) && NativeMethods.IsIconic(windowHandle);

    public bool BringToFront(nint windowHandle)
    {
        if (!Exists(windowHandle))
        {
            return false;
        }

        // Restaurar antes de activar: una ventana minimizada no puede pasar a primer plano.
        if (NativeMethods.IsIconic(windowHandle))
        {
            NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_RESTORE);
        }

        if (NativeMethods.SetForegroundWindow(windowHandle))
        {
            return true;
        }

        // Windows solo permite cambiar el primer plano al hilo que ya lo tiene. Al
        // engancharse temporalmente a su cola de entrada, CMPROYECTOSDESK pasa a contar como ese
        // hilo durante el instante que dura la operación.
        var foreground = NativeMethods.GetForegroundWindow();
        var foregroundThread = NativeMethods.GetWindowThreadProcessId(foreground, out _);
        var targetThread = NativeMethods.GetWindowThreadProcessId(windowHandle, out _);
        var currentThread = NativeMethods.GetCurrentThreadId();

        if (foregroundThread == 0 || targetThread == 0)
        {
            return false;
        }

        var attachedForeground = NativeMethods.AttachThreadInput(currentThread, foregroundThread, true);
        var attachedTarget = NativeMethods.AttachThreadInput(currentThread, targetThread, true);

        try
        {
            NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_SHOW);
            var result = NativeMethods.SetForegroundWindow(windowHandle);

            if (!result)
            {
                _logger.LogDebug(
                    "Windows no ha permitido activar la ventana {Handle}; puede pertenecer a un proceso elevado.",
                    windowHandle);
            }

            return result;
        }
        finally
        {
            // Desengancharse siempre: dejar los hilos unidos afectaría al foco de todo el
            // escritorio, no solo al de CMPROYECTOSDESK.
            if (attachedTarget)
            {
                NativeMethods.AttachThreadInput(currentThread, targetThread, false);
            }

            if (attachedForeground)
            {
                NativeMethods.AttachThreadInput(currentThread, foregroundThread, false);
            }
        }
    }

    public bool Minimize(nint windowHandle)
    {
        if (!Exists(windowHandle))
        {
            return false;
        }

        // SW_MINIMIZE conserva la aplicación abierta: solo la quita de la vista (§11).
        return NativeMethods.ShowWindow(windowHandle, NativeMethods.SW_MINIMIZE);
    }

    public async Task<CloseOutcome> CloseGracefullyAsync(
        nint windowHandle, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (!Exists(windowHandle))
        {
            return CloseOutcome.AlreadyGone;
        }

        // WM_CLOSE es exactamente lo que Windows envía al pulsar la equis: la aplicación
        // decide si cierra, si pregunta o si se niega. CMPROYECTOSDESK no fuerza nada (§20).
        if (!NativeMethods.PostMessage(windowHandle, NativeMethods.WM_CLOSE, nint.Zero, nint.Zero))
        {
            var error = Marshal.GetLastWin32Error();
            _logger.LogWarning(
                "No se pudo enviar la petición de cierre a {Handle} (error {Error}).", windowHandle, error);

            return CloseOutcome.Denied;
        }

        var deadline = DateTimeOffset.UtcNow + timeout;

        while (DateTimeOffset.UtcNow < deadline)
        {
            if (!Exists(windowHandle))
            {
                return CloseOutcome.Closed;
            }

            // Sondeo espaciado: la alternativa sería enganchar un evento de destrucción por
            // cada ventana que se cierra, y no compensa para una espera de unos segundos.
            await Task.Delay(150, cancellationToken).ConfigureAwait(false);
        }

        // Que siga abierta casi siempre significa que hay un diálogo de guardado esperando.
        // Insistir con más mensajes de cierre solo apilaría diálogos.
        _logger.LogInformation(
            "La ventana {Handle} sigue abierta tras {Seconds} s; probablemente pide guardar cambios.",
            windowHandle,
            timeout.TotalSeconds);

        return CloseOutcome.StillOpen;
    }

    public bool ForceClose(int processId)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(processId);

            _logger.LogWarning(
                "Cierre forzado del proceso {Name} ({Id}) a petición explícita del usuario.",
                process.ProcessName,
                processId);

            process.Kill();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo forzar el cierre del proceso {Id}.", processId);
            return false;
        }
    }

    public WindowLayout? CaptureLayout(nint windowHandle)
    {
        if (!Exists(windowHandle))
        {
            return null;
        }

        var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };

        if (!NativeMethods.GetWindowPlacement(windowHandle, ref placement))
        {
            _logger.LogDebug("GetWindowPlacement falló para {Handle}.", windowHandle);
            return null;
        }

        // rcNormalPosition guarda dónde estaría la ventana si no estuviera maximizada ni
        // minimizada: es lo que hay que recordar para devolverla a su sitio.
        var rect = placement.rcNormalPosition;

        var monitor = _monitors.GetMonitorFromPoint(rect.Left + 1, rect.Top + 1)
                      ?? _monitors.GetPrimaryMonitor();

        return new WindowLayout
        {
            MonitorId = monitor.DeviceName,
            X = rect.Left,
            Y = rect.Top,
            Width = rect.Right - rect.Left,
            Height = rect.Bottom - rect.Top,
            WindowState = placement.showCmd switch
            {
                NativeMethods.SW_SHOWMAXIMIZED => WindowVisualState.Maximized,
                NativeMethods.SW_SHOWMINIMIZED => WindowVisualState.Minimized,
                _ => WindowVisualState.Normal,
            },
            DpiScale = monitor.DpiScale,
        };
    }

    public bool ApplyLayout(nint windowHandle, WindowLayout layout, double currentDpiScale)
    {
        ArgumentNullException.ThrowIfNull(layout);

        if (!Exists(windowHandle))
        {
            return false;
        }

        // Si la escala de pantalla ha cambiado desde que se guardó la posición, las
        // coordenadas de entonces ya no significan lo mismo: se reescalan (§29, pruebas de
        // escalado al 100, 125, 150 y 200 %).
        var factor = layout.DpiScale > 0 ? currentDpiScale / layout.DpiScale : 1.0;

        var placement = new WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<WINDOWPLACEMENT>(),
            showCmd = layout.WindowState switch
            {
                WindowVisualState.Maximized => NativeMethods.SW_SHOWMAXIMIZED,
                WindowVisualState.Minimized => NativeMethods.SW_SHOWMINIMIZED,
                _ => NativeMethods.SW_SHOWNORMAL,
            },
            rcNormalPosition = new RECT
            {
                Left = (int)Math.Round(layout.X * factor),
                Top = (int)Math.Round(layout.Y * factor),
                Right = (int)Math.Round((layout.X + layout.Width) * factor),
                Bottom = (int)Math.Round((layout.Y + layout.Height) * factor),
            },
        };

        if (NativeMethods.SetWindowPlacement(windowHandle, ref placement))
        {
            return true;
        }

        _logger.LogDebug("SetWindowPlacement falló para {Handle}.", windowHandle);
        return false;
    }
}
