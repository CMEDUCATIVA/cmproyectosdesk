using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Escáner de ventanas del escritorio (§16).
///
/// Enumerar es fácil; lo difícil es filtrar. Windows mantiene cientos de ventanas de nivel
/// superior que no son ventanas en el sentido que le da el usuario: superficies invisibles
/// de aplicaciones de la Tienda, contenedores del shell, ventanas de herramientas,
/// mensajes ocultos. Ofrecer esa lista en bruto haría inservible la pantalla de «Agregar
/// ventana abierta», así que aquí se descarta todo lo que no sea algo que el usuario
/// reconocería al verlo en la barra de tareas.
/// </summary>
public sealed class WindowScannerService : IWindowScanner
{
    /// <summary>Clases del shell que nunca son ventanas de usuario.</summary>
    private static readonly HashSet<string> ExcludedClasses = new(StringComparer.Ordinal)
    {
        "Shell_TrayWnd",              // barra de tareas
        "Shell_SecondaryTrayWnd",     // barra de tareas de los monitores secundarios
        "Progman",                    // escritorio
        "WorkerW",                    // capa del fondo de escritorio
        "Button",                     // botón Inicio antiguo
        "DV2ControlHost",             // menú Inicio antiguo
        "MsgrIMEWindowClass",
        "SysShadow",
        "TaskListThumbnailWnd",       // miniaturas de la barra de tareas
        "ForegroundStaging",
        "XamlExplorerHostIslandWindow", // vista de tareas y ventanas de sistema en XAML
        "Windows.UI.Core.CoreWindow",   // superficies de aplicaciones de la Tienda
        "ApplicationManagerDesktopShellWindow",
        "EdgeUiInputTopWndClass",
        "NativeHWNDHost",
        "Windows.Internal.Shell.TabProxyWindow",
    };

    /// <summary>Procesos cuyo escritorio no representa documentos del usuario.</summary>
    private static readonly HashSet<string> ExcludedProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "TextInputHost",
        "ShellExperienceHost",
        "StartMenuExperienceHost",
        "SearchHost",
        "SearchUI",
        "LockApp",
        "PeopleExperienceHost",
        "SystemSettings",
        "ApplicationFrameHost",   // solo el marco; la ventana real la aporta la aplicación
    };

    private readonly ILogger<WindowScannerService> _logger;
    private readonly IMonitorService _monitors;

    public WindowScannerService(IMonitorService monitors, ILogger<WindowScannerService> logger)
    {
        _monitors = monitors;
        _logger = logger;
    }

    public IReadOnlyList<WindowReference> GetWindows()
    {
        var results = new List<WindowReference>();
        var order = 0;

        // EnumWindows recorre en orden Z: la primera devuelta es la más al frente, así que
        // el índice sirve directamente como profundidad.
        NativeMethods.EnumWindowsProc callback = (hwnd, _) =>
        {
            if (!IsUserWindow(hwnd))
            {
                return true;
            }

            var reference = Describe(hwnd, order);
            if (reference is not null)
            {
                results.Add(reference);
                order++;
            }

            return true;
        };

        if (!NativeMethods.EnumWindows(callback, nint.Zero))
        {
            _logger.LogWarning("EnumWindows falló (error {Error}).", Marshal.GetLastWin32Error());
        }

        return results;
    }

    public WindowReference? Describe(nint windowHandle) =>
        NativeMethods.IsWindow(windowHandle) ? Describe(windowHandle, 0) : null;

    public bool IsPickable(nint windowHandle) =>
        NativeMethods.IsWindow(windowHandle) && IsUserWindow(windowHandle);

    /// <summary>
    /// Criterio de «esto es una ventana que el usuario reconoce». Cada descarte responde a
    /// un caso concreto que, sin él, ensuciaría la lista.
    /// </summary>
    private bool IsUserWindow(nint hwnd)
    {
        // Invisible: nunca se ofrece.
        if (!NativeMethods.IsWindowVisible(hwnd))
        {
            return false;
        }

        // Sin título no hay forma de que el usuario la identifique.
        if (NativeMethods.GetWindowTextLengthW(hwnd) == 0)
        {
            return false;
        }

        // Ventana de herramientas: paletas y superficies auxiliares, fuera de Alt+Tab.
        // El propio panel de CMPROYECTOSDESK es una de ellas, así que también se excluye a sí mismo.
        var exStyle = NativeMethods.GetWindowLongPtr(hwnd, WindowStylesEx.GWL_EXSTYLE);
        if ((exStyle & WindowStylesEx.WS_EX_TOOLWINDOW) != 0)
        {
            return false;
        }

        // Solo ventanas raíz: los diálogos y las ventanas propiedad de otra se representan
        // por su ventana principal.
        if (NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOTOWNER) != hwnd)
        {
            return false;
        }

        // Ocultas por composición: aplicaciones de la Tienda suspendidas. Siguen «visibles»
        // para Win32 pero no se ven en pantalla.
        if (NativeMethods.DwmGetWindowAttribute(
                hwnd, NativeMethods.DWMWA_CLOAKED, out var cloaked, sizeof(int)) == 0 && cloaked != 0)
        {
            return false;
        }

        return !ExcludedClasses.Contains(GetClassName(hwnd));
    }

    private WindowReference? Describe(nint hwnd, int zOrder)
    {
        try
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var rawProcessId);
            var processId = (int)rawProcessId;

            var (processName, executablePath, isElevated) = DescribeProcess(processId);

            if (ExcludedProcesses.Contains(processName))
            {
                return null;
            }

            NativeMethods.GetWindowRect(hwnd, out var rect);

            var placement = new WINDOWPLACEMENT { length = Marshal.SizeOf<WINDOWPLACEMENT>() };
            NativeMethods.GetWindowPlacement(hwnd, ref placement);

            return new WindowReference
            {
                Handle = hwnd,
                Title = GetWindowTitle(hwnd),
                ClassName = GetClassName(hwnd),
                ProcessId = processId,
                ProcessName = processName,
                ExecutablePath = executablePath,
                IsVisible = NativeMethods.IsWindowVisible(hwnd),
                IsMinimized = NativeMethods.IsIconic(hwnd),
                IsMaximized = placement.showCmd == NativeMethods.SW_SHOWMAXIMIZED,
                Bounds = new WindowRect(rect.Left, rect.Top, rect.Right, rect.Bottom),
                MonitorDeviceName = _monitors
                    .GetMonitorFromPoint(rect.Left + 1, rect.Top + 1)?.DeviceName,
                ZOrder = zOrder,
                IsElevated = isElevated,
            };
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo describir la ventana {Handle}.", hwnd);
            return null;
        }
    }

    /// <summary>
    /// Datos del proceso dueño de la ventana. Si no se puede abrir el proceso, casi siempre
    /// es porque corre con más privilegios que CMPROYECTOSDESK: eso mismo se anota, porque después
    /// determina qué operaciones se podrán hacer sobre su ventana (§20).
    /// </summary>
    private (string Name, string? Path, bool IsElevated) DescribeProcess(int processId)
    {
        var name = string.Empty;

        try
        {
            using var process = Process.GetProcessById(processId);
            name = process.ProcessName;
        }
        catch
        {
            // El proceso puede haber terminado entre la enumeración y esta consulta.
        }

        var handle = NativeMethods.OpenProcess(
            NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)processId);

        if (handle == nint.Zero)
        {
            return (name, null, true);
        }

        try
        {
            var buffer = new StringBuilder(1024);
            var size = (uint)buffer.Capacity;

            return NativeMethods.QueryFullProcessImageNameW(handle, 0, buffer, ref size)
                ? (name, buffer.ToString(), false)
                : (name, null, false);
        }
        finally
        {
            NativeMethods.CloseHandle(handle);
        }
    }

    private static string GetWindowTitle(nint hwnd)
    {
        var length = NativeMethods.GetWindowTextLengthW(hwnd);
        if (length <= 0)
        {
            return string.Empty;
        }

        var buffer = new StringBuilder(length + 1);
        NativeMethods.GetWindowTextW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    private static string GetClassName(nint hwnd)
    {
        var buffer = new StringBuilder(256);
        NativeMethods.GetClassNameW(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }
}
