using System.Runtime.InteropServices;

namespace CMPROYECTOSDESK.WindowsIntegration.Native;

// Estructuras y constantes de Win32 usadas por CMPROYECTOSDESK. Se mantienen agrupadas aquí para
// que la lista de APIs nativas del §31 se pueda leer de un vistazo.

[StructLayout(LayoutKind.Sequential)]
internal struct RECT
{
    public int Left;
    public int Top;
    public int Right;
    public int Bottom;
}

[StructLayout(LayoutKind.Sequential)]
internal struct POINT
{
    public int X;
    public int Y;
}

[StructLayout(LayoutKind.Sequential)]
internal struct SIZE
{
    public int Width;
    public int Height;
}

/// <summary>
/// Cómo tiene que dibujar el compositor una miniatura en vivo: en qué rectángulo de nuestra
/// ventana, con cuánta opacidad y si se ve o no.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct DWM_THUMBNAIL_PROPERTIES
{
    public int dwFlags;
    public RECT rcDestination;
    public RECT rcSource;
    public byte opacity;

    [MarshalAs(UnmanagedType.Bool)]
    public bool fVisible;

    /// <summary>Sin el marco de la ventana: interesa el contenido, no su barra de título.</summary>
    [MarshalAs(UnmanagedType.Bool)]
    public bool fSourceClientAreaOnly;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct MONITORINFOEX
{
    public int cbSize;
    public RECT rcMonitor;
    public RECT rcWork;
    public uint dwFlags;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
    public string szDevice;
}

[StructLayout(LayoutKind.Sequential)]
internal struct MSLLHOOKSTRUCT
{
    public POINT pt;
    public uint mouseData;
    public uint flags;
    public uint time;
    public nuint dwExtraInfo;
}

/// <summary>
/// Posición y estado completos de una ventana. A diferencia de GetWindowRect, guarda el
/// rectángulo «normal» aunque la ventana esté maximizada o minimizada, que es lo que hace
/// falta para restaurarla donde estaba (§11).
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct WINDOWPLACEMENT
{
    public int length;
    public int flags;
    public int showCmd;
    public POINT ptMinPosition;
    public POINT ptMaxPosition;
    public RECT rcNormalPosition;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
internal struct SHFILEINFO
{
    public nint hIcon;
    public int iIcon;
    public uint dwAttributes;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string szDisplayName;

    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
    public string szTypeName;
}

/// <summary>Opciones de <c>SHGetFileInfo</c>.</summary>
[Flags]
internal enum ShellFileInfoFlags : uint
{
    Icon = 0x000000100,
    LargeIcon = 0x000000000,
    SmallIcon = 0x000000001,
    OpenIcon = 0x000000002,

    /// <summary>Permite pedir el icono de una ruta que ya no existe, por su extensión.</summary>
    UseFileAttributes = 0x000000010,

    Typename = 0x000000400,
}

internal static class FileAttributes
{
    public const uint Normal = 0x00000080;
    public const uint Directory = 0x00000010;
}

[StructLayout(LayoutKind.Sequential)]
internal struct WINDOWCOMPOSITIONATTRIBDATA
{
    public int Attribute;
    public nint Data;
    public int SizeOfData;
}

[StructLayout(LayoutKind.Sequential)]
internal struct ACCENTPOLICY
{
    public int AccentState;
    public int AccentFlags;
    public int GradientColor;
    public int AnimationId;
}

/// <summary>Modos de <c>ACCENTPOLICY.AccentState</c> (API no documentada de user32).</summary>
internal static class AccentState
{
    public const int Disabled = 0;
    public const int EnableGradient = 1;
    public const int EnableTransparentGradient = 2;
    public const int EnableBlurBehind = 3;
    public const int EnableAcrylicBlurBehind = 4;
    public const int EnableHostBackdrop = 5;
    public const int InvalidState = 6;
}

internal static class WindowCompositionAttribute
{
    public const int AccentPolicy = 19;
}

/// <summary>Estilos extendidos de ventana usados por el panel.</summary>
internal static class WindowStylesEx
{
    public const int GWL_EXSTYLE = -20;

    /// <summary>Fuera de Alt+Tab y de la barra de tareas.</summary>
    public const int WS_EX_TOOLWINDOW = 0x00000080;

    /// <summary>Nunca recibe el foco al hacer clic; el panel sí lo quiere, así que no se usa por defecto.</summary>
    public const int WS_EX_NOACTIVATE = 0x08000000;

    public const int WS_EX_APPWINDOW = 0x00040000;
    public const int WS_EX_TRANSPARENT = 0x00000020;
    public const int WS_EX_LAYERED = 0x00080000;
}

internal static class SetWindowPosFlags
{
    public const uint SWP_NOSIZE = 0x0001;
    public const uint SWP_NOMOVE = 0x0002;
    public const uint SWP_NOZORDER = 0x0004;
    public const uint SWP_NOACTIVATE = 0x0010;
    public const uint SWP_SHOWWINDOW = 0x0040;
    public const uint SWP_FRAMECHANGED = 0x0020;
}

internal static class WindowMessages
{
    public const int WM_SETTINGCHANGE = 0x001A;
    public const int WM_THEMECHANGED = 0x031A;
    public const int WM_DWMCOLORIZATIONCOLORCHANGED = 0x0320;
    public const int WM_DWMCOMPOSITIONCHANGED = 0x031E;
    public const int WM_DISPLAYCHANGE = 0x007E;
    public const int WM_DPICHANGED = 0x02E0;
    public const int WM_HOTKEY = 0x0312;
    public const int WM_MOUSEMOVE = 0x0200;
}

/// <summary>Modificadores de <c>RegisterHotKey</c>.</summary>
[Flags]
internal enum HotkeyModifiers : uint
{
    None = 0x0000,
    Alt = 0x0001,
    Control = 0x0002,
    Shift = 0x0004,
    Win = 0x0008,

    /// <summary>Evita la repetición automática mientras se mantiene pulsada la combinación.</summary>
    NoRepeat = 0x4000,
}

internal enum MonitorDpiType
{
    Effective = 0,
    Angular = 1,
    Raw = 2,
}

internal static class MonitorFlags
{
    public const uint MONITORINFOF_PRIMARY = 0x00000001;
    public const uint MONITOR_DEFAULTTONULL = 0x00000000;
    public const uint MONITOR_DEFAULTTOPRIMARY = 0x00000001;
    public const uint MONITOR_DEFAULTTONEAREST = 0x00000002;
}
