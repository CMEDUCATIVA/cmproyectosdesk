using System.Runtime.InteropServices;

namespace CMPROYECTOSDESK.WindowsIntegration.Native;

/// <summary>
/// Declaraciones P/Invoke. Todo el acceso nativo de CMPROYECTOSDESK pasa por aquí: ningún otro
/// archivo declara <c>DllImport</c>, de modo que la lista de APIs Win32 que exige el §31
/// es exactamente el contenido de esta clase.
/// </summary>
internal static class NativeMethods
{
    private const string User32 = "user32.dll";
    private const string Gdi32 = "gdi32.dll";
    private const string Shcore = "shcore.dll";
    private const string Kernel32 = "kernel32.dll";

    // ---------------------------------------------------------------- Monitores y DPI

    internal delegate bool MonitorEnumProc(nint hMonitor, nint hdc, ref RECT rect, nint data);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumDisplayMonitors(nint hdc, nint clipRect, MonitorEnumProc callback, nint data);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetMonitorInfo(nint hMonitor, ref MONITORINFOEX info);

    [DllImport(User32)]
    internal static extern nint MonitorFromPoint(POINT pt, uint flags);

    [DllImport(User32)]
    internal static extern nint MonitorFromWindow(nint hwnd, uint flags);

    /// <summary>
    /// Escala real del monitor. Vive en shcore.dll desde Windows 8.1; si la llamada falla
    /// se asume 96 ppp en vez de propagar el error.
    /// </summary>
    [DllImport(Shcore)]
    internal static extern int GetDpiForMonitor(nint hMonitor, MonitorDpiType dpiType, out uint dpiX, out uint dpiY);

    // ------------------------------------------------------------------- Ventanas

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPos(
        nint hwnd, nint hwndInsertAfter, int x, int y, int cx, int cy, uint flags);

    [DllImport(User32, EntryPoint = "GetWindowLongPtrW", SetLastError = true)]
    internal static extern nint GetWindowLongPtr(nint hwnd, int index);

    [DllImport(User32, EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    internal static extern nint SetWindowLongPtr(nint hwnd, int index, nint newLong);

    [DllImport(User32, SetLastError = true)]
    internal static extern int SetWindowRgn(nint hwnd, nint hRgn, [MarshalAs(UnmanagedType.Bool)] bool redraw);

    [DllImport(Gdi32)]
    internal static extern nint CreateRoundRectRgn(
        int left, int top, int right, int bottom, int widthEllipse, int heightEllipse);

    [DllImport(Gdi32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DeleteObject(nint hObject);

    /// <summary>
    /// API no documentada pero estable desde Windows 10 1803: es la única forma de pedir
    /// acrílico en una ventana Win32 clásica. Si falla, CMPROYECTOSDESK cae a fondo sólido (§3).
    /// </summary>
    [DllImport(User32, SetLastError = true)]
    internal static extern int SetWindowCompositionAttribute(nint hwnd, ref WINDOWCOMPOSITIONATTRIBDATA data);

    // ------------------------------------------------------- Enumeración de ventanas

    internal delegate bool EnumWindowsProc(nint hwnd, nint lParam);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool EnumWindows(EnumWindowsProc callback, nint lParam);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetWindowTextW(nint hwnd, System.Text.StringBuilder text, int maxCount);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetWindowTextLengthW(nint hwnd);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern int GetClassNameW(nint hwnd, System.Text.StringBuilder name, int maxCount);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowRect(nint hwnd, out RECT rect);

    [DllImport(User32)]
    internal static extern nint GetAncestor(nint hwnd, uint flags);

    /// <summary>GA_ROOTOWNER: ventana de nivel superior real, saltando propietarios y diálogos.</summary>
    internal const uint GA_ROOTOWNER = 3;

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT placement);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetWindowPlacement(nint hwnd, ref WINDOWPLACEMENT placement);

    /// <summary>
    /// Detecta ventanas «ocultas por composición»: las aplicaciones de la Tienda dejan
    /// ventanas vivas pero invisibles al suspenderse, y sin esta comprobación aparecerían
    /// en la lista como si estuvieran abiertas.
    /// </summary>
    [DllImport("dwmapi.dll")]
    internal static extern int DwmGetWindowAttribute(
        nint hwnd, int attribute, out int value, int size);

    internal const int DWMWA_CLOAKED = 14;

    // ------------------------------------------------- Miniaturas en vivo del compositor
    //
    // Es la misma pieza que usa la barra de tareas para sus vistas previas: se le dice al
    // compositor «dibuja la ventana X dentro de este rectángulo de mi ventana» y a partir de
    // ahí la pinta él, en vivo, sin que nadie tenga que capturar nada.
    //
    // Medido en este equipo: sigue dibujando aunque la ventana de origen esté minimizada.

    [DllImport("dwmapi.dll")]
    internal static extern int DwmRegisterThumbnail(nint destination, nint source, out nint thumbnail);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmUnregisterThumbnail(nint thumbnail);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmUpdateThumbnailProperties(
        nint thumbnail, ref DWM_THUMBNAIL_PROPERTIES properties);

    [DllImport("dwmapi.dll")]
    internal static extern int DwmQueryThumbnailSourceSize(nint thumbnail, out SIZE size);

    internal const int DWM_TNP_RECTDESTINATION = 0x00000001;
    internal const int DWM_TNP_OPACITY = 0x00000004;
    internal const int DWM_TNP_VISIBLE = 0x00000008;
    internal const int DWM_TNP_SOURCECLIENTAREAONLY = 0x00000010;

    // -------------------------------------------------------------------- Procesos

    [DllImport(Kernel32, SetLastError = true)]
    internal static extern nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint processId);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool QueryFullProcessImageNameW(
        nint process, uint flags, System.Text.StringBuilder path, ref uint size);

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool CloseHandle(nint handle);

    /// <summary>PROCESS_QUERY_LIMITED_INFORMATION: basta para leer la ruta y no exige elevación.</summary>
    internal const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    /// <summary>PROCESS_VM_READ: hace falta además para leer la línea de órdenes del proceso.</summary>
    internal const uint PROCESS_VM_READ = 0x0010;

    [DllImport(Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ReadProcessMemory(
        nint process, nint address, nint buffer, nint size, out nint read);

    /// <summary>
    /// Windows no publica la línea de órdenes de otro proceso por ninguna vía documentada
    /// y barata: hay que leerla de su bloque de entorno, y el único camino hasta él es esta
    /// función. La alternativa es WMI, que responde en cientos de milisegundos y arrastra
    /// un paquete entero; esto son dos lecturas de memoria.
    ///
    /// Al ser API interna puede cambiar entre versiones de Windows, así que quien la use
    /// tiene que tratar el fallo como normal y seguir sin ella. Se pide
    /// ProcessBasicInformation (0), que es de las pocas partes estables desde hace décadas.
    /// </summary>
    [DllImport("ntdll.dll")]
    internal static extern int NtQueryInformationProcess(
        nint process, int infoClass, out ProcessBasicInformation info, int size, out int returned);

    /// <summary>Distribución de 64 bits; el puntero al bloque de entorno es el segundo campo.</summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessBasicInformation
    {
        internal nint ExitStatus;
        internal nint PebBaseAddress;
        internal nint AffinityMask;
        internal nint BasePriority;
        internal nint UniqueProcessId;
        internal nint InheritedFromUniqueProcessId;
    }

    /// <summary>
    /// Cadena de Windows en su forma nativa: no acaba en cero, lleva su longitud delante.
    /// La longitud va en bytes, no en caracteres.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    internal struct UnicodeString
    {
        internal ushort Length;
        internal ushort MaximumLength;
        internal nint Buffer;
    }

    /// <summary>Desplazamiento del puntero a los parámetros dentro del bloque de entorno (x64).</summary>
    internal const int PebProcessParametersOffset = 0x20;

    /// <summary>Desplazamiento de la carpeta actual dentro de los parámetros (x64).</summary>
    internal const int ParametersCurrentDirectoryOffset = 0x38;

    /// <summary>Desplazamiento de la línea de órdenes dentro de los parámetros (x64).</summary>
    internal const int ParametersCommandLineOffset = 0x70;

    // ----------------------------------------------------------- Cierre de ventanas

    /// <summary>
    /// Se usa PostMessage y no SendMessage: WM_CLOSE puede abrir un diálogo de guardado,
    /// y SendMessage dejaría a CMPROYECTOSDESK bloqueado hasta que el usuario respondiera (§20).
    /// </summary>
    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool PostMessage(nint hwnd, uint msg, nint wParam, nint lParam);

    internal const uint WM_CLOSE = 0x0010;

    // ------------------------------------------------- Eventos del sistema de ventanas

    internal delegate void WinEventProc(
        nint hook, uint eventType, nint hwnd, int objectId, int childId, uint threadId, uint time);

    [DllImport(User32, SetLastError = true)]
    internal static extern nint SetWinEventHook(
        uint eventMin, uint eventMax, nint module, WinEventProc callback,
        uint processId, uint threadId, uint flags);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWinEvent(nint hook);

    internal const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    internal const uint EVENT_SYSTEM_MINIMIZESTART = 0x0016;
    internal const uint EVENT_SYSTEM_MINIMIZEEND = 0x0017;
    internal const uint EVENT_OBJECT_CREATE = 0x8000;
    internal const uint EVENT_OBJECT_DESTROY = 0x8001;
    internal const uint EVENT_OBJECT_NAMECHANGE = 0x800C;

    internal const uint WINEVENT_OUTOFCONTEXT = 0x0000;
    internal const uint WINEVENT_SKIPOWNPROCESS = 0x0002;

    internal const int OBJID_WINDOW = 0;

    // ------------------------------------------------------- Activación de ventanas

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool ShowWindow(nint hwnd, int command);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SetForegroundWindow(nint hwnd);

    [DllImport(User32)]
    internal static extern nint GetForegroundWindow();

    [DllImport(User32)]
    internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint processId);

    /// <summary>
    /// Windows solo deja poner una ventana en primer plano al hilo que ya tiene el foco.
    /// Enganchar temporalmente la entrada de los dos hilos es la forma admitida de saltarse
    /// esa restricción sin recurrir a trucos con teclas fantasma.
    /// </summary>
    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool AttachThreadInput(uint attachTo, uint attachFrom, [MarshalAs(UnmanagedType.Bool)] bool attach);

    [DllImport(Kernel32)]
    internal static extern uint GetCurrentThreadId();

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsIconic(nint hwnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindow(nint hwnd);

    [DllImport(User32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool IsWindowVisible(nint hwnd);

    internal const int SW_HIDE = 0;
    internal const int SW_SHOWNORMAL = 1;
    internal const int SW_SHOWMINIMIZED = 2;
    internal const int SW_SHOWMAXIMIZED = 3;
    internal const int SW_SHOW = 5;
    internal const int SW_MINIMIZE = 6;
    internal const int SW_RESTORE = 9;

    // ------------------------------------------------------------------ Cursor y hooks

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool GetCursorPos(out POINT point);

    /// <summary>Ventana que hay bajo un punto de la pantalla. Se usa al señalar ventanas.</summary>
    [DllImport(User32)]
    internal static extern nint WindowFromPoint(POINT point);

    internal delegate nint LowLevelMouseProc(int code, nint wParam, nint lParam);

    /// <summary>
    /// Igual que el de ratón pero para teclado. Va aparte porque el marshalling del
    /// delegado es parte de la firma: un mismo <c>SetWindowsHookEx</c> no puede recibir dos
    /// tipos de callback distintos.
    /// </summary>
    internal delegate nint LowLevelKeyboardProc(int code, nint wParam, nint lParam);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint SetWindowsHookEx(int idHook, LowLevelMouseProc callback, nint hMod, uint threadId);

    [DllImport(User32, CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "SetWindowsHookExW")]
    internal static extern nint SetWindowsKeyboardHookEx(
        int idHook, LowLevelKeyboardProc callback, nint hMod, uint threadId);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnhookWindowsHookEx(nint hook);

    [DllImport(User32)]
    internal static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

    [DllImport(Kernel32, CharSet = CharSet.Unicode, SetLastError = true)]
    internal static extern nint GetModuleHandle(string? moduleName);

    internal const int WH_MOUSE_LL = 14;
    internal const int WH_KEYBOARD_LL = 13;

    internal const int WM_MOUSEMOVE = 0x0200;
    internal const int WM_LBUTTONDOWN = 0x0201;
    internal const int WM_LBUTTONUP = 0x0202;
    internal const int WM_RBUTTONDOWN = 0x0204;
    internal const int WM_KEYDOWN = 0x0100;
    internal const int WM_SYSKEYDOWN = 0x0104;

    internal const int VK_ESCAPE = 0x1B;

    // ------------------------------------------------------------------ Atajo global

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool RegisterHotKey(nint hwnd, int id, uint modifiers, uint virtualKey);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool UnregisterHotKey(nint hwnd, int id);

    // ---------------------------------------------------------------------- Iconos

    private const string Shell32 = "shell32.dll";

    [DllImport(Shell32, CharSet = CharSet.Unicode)]
    internal static extern nint SHGetFileInfo(
        string path, uint fileAttributes, ref SHFILEINFO info, uint sizeOfInfo, uint flags);

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool DestroyIcon(nint icon);

    // --------------------------------------------------------------- Parámetros del sistema

    [DllImport(User32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    internal static extern bool SystemParametersInfo(uint action, uint param, ref int result, uint winIni);

    internal const uint SPI_GETCLIENTAREAANIMATION = 0x1042;
}
