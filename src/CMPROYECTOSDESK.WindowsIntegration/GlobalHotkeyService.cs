using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Registra el atajo global que muestra u oculta el panel (§17). Si la combinación ya está
/// ocupada por otra aplicación, se registra el fallo y CMPROYECTOSDESK sigue funcionando con la
/// activación por borde y el icono de bandeja.
/// </summary>
public sealed class GlobalHotkeyService : IGlobalHotkeyService
{
    private const int HotkeyId = 0xA17B;

    private readonly ILogger<GlobalHotkeyService> _logger;
    private HwndSource? _source;
    private nint _handle;
    private bool _disposed;

    public GlobalHotkeyService(ILogger<GlobalHotkeyService> logger)
    {
        _logger = logger;
    }

    public string? RegisteredGesture { get; private set; }

    public event EventHandler? Pressed;

    public bool Register(nint windowHandle, string gesture)
    {
        Unregister();

        if (!TryParseGesture(gesture, out var modifiers, out var virtualKey))
        {
            _logger.LogWarning("El atajo «{Gesture}» no se pudo interpretar.", gesture);
            return false;
        }

        _source = HwndSource.FromHwnd(windowHandle);
        if (_source is null)
        {
            _logger.LogWarning("No hay ventana donde recibir WM_HOTKEY.");
            return false;
        }

        // NoRepeat evita que mantener pulsada la combinación dispare el panel una y otra vez.
        if (!NativeMethods.RegisterHotKey(
                windowHandle, HotkeyId, (uint)(modifiers | HotkeyModifiers.NoRepeat), virtualKey))
        {
            _logger.LogWarning(
                "El atajo «{Gesture}» ya lo tiene otra aplicación (error {Error}).",
                gesture,
                Marshal.GetLastWin32Error());

            _source = null;
            return false;
        }

        _source.AddHook(WndProc);
        _handle = windowHandle;
        RegisteredGesture = gesture;
        _logger.LogInformation("Atajo global registrado: {Gesture}.", gesture);
        return true;
    }

    public bool IsValidGesture(string gesture) => TryParseGesture(gesture, out _, out _);

    public void Unregister()
    {
        if (_handle == nint.Zero)
        {
            return;
        }

        NativeMethods.UnregisterHotKey(_handle, HotkeyId);
        _source?.RemoveHook(WndProc);
        _source = null;
        _handle = nint.Zero;
        RegisteredGesture = null;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        Unregister();
        _disposed = true;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WindowMessages.WM_HOTKEY && (int)wParam == HotkeyId)
        {
            handled = true;
            Pressed?.Invoke(this, EventArgs.Empty);
        }

        return nint.Zero;
    }

    /// <summary>
    /// Interpreta cadenas del estilo «Ctrl+Alt+Space» o «Win+Shift+V». Se admiten los
    /// nombres en inglés de <see cref="Key"/> porque son los que se guardan en los ajustes.
    /// </summary>
    internal static bool TryParseGesture(string gesture, out HotkeyModifiers modifiers, out uint virtualKey)
    {
        modifiers = HotkeyModifiers.None;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(gesture))
        {
            return false;
        }

        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
        {
            return false;
        }

        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var isLast = i == parts.Length - 1;

            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    modifiers |= HotkeyModifiers.Control;
                    continue;
                case "alt":
                    modifiers |= HotkeyModifiers.Alt;
                    continue;
                case "shift":
                    modifiers |= HotkeyModifiers.Shift;
                    continue;
                case "win" or "windows":
                    modifiers |= HotkeyModifiers.Win;
                    continue;
            }

            if (!isLast || !Enum.TryParse<Key>(part, ignoreCase: true, out var key) || key == Key.None)
            {
                return false;
            }

            virtualKey = (uint)KeyInterop.VirtualKeyFromKey(key);
        }

        // Un atajo global sin modificadores secuestraría una tecla en todo el sistema.
        return virtualKey != 0 && modifiers != HotkeyModifiers.None;
    }
}
