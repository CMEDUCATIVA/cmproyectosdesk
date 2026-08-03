using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Señalar una ventana con el ratón para vincularla (§16).
///
/// **Por qué un hook y no capturar el ratón.** Con <c>SetCapture</c> el panel recibiría los
/// movimientos, pero la captura se pierde en cuanto el usuario pulsa sobre otra aplicación,
/// que es justo el gesto que hay que reconocer. El hook de bajo nivel ve todo el ratón
/// venga de donde venga y, además, permite **tragarse el clic**: sin eso, elegir una ventana
/// de Word pulsando encima escribiría también dentro del documento.
///
/// El hook solo se instala mientras dura la elección. No queda nada residente: se pone al
/// empezar y se quita al terminar, se acepte o se cancele.
/// </summary>
public sealed class WindowPickerService : IWindowPicker, IDisposable
{
    private readonly IWindowScanner _scanner;
    private readonly ILogger<WindowPickerService> _logger;
    private readonly uint _ownProcessId = (uint)Environment.ProcessId;

    // Los delegados se guardan en campos a propósito. Si solo existieran como argumento de
    // SetWindowsHookEx, el recolector podría llevárselos y el hook fallaría al invocarlos.
    private NativeMethods.LowLevelMouseProc? _mouseProc;
    private NativeMethods.LowLevelKeyboardProc? _keyboardProc;

    private nint _mouseHook;
    private nint _keyboardHook;

    private TaskCompletionSource<WindowReference?>? _completion;
    private WindowReference? _target;
    private nint _targetHandle;
    private bool _swallowNextRelease;

    public WindowPickerService(IWindowScanner scanner, ILogger<WindowPickerService> logger)
    {
        _scanner = scanner;
        _logger = logger;
    }

    public event EventHandler<WindowReference?>? TargetChanged;

    public bool IsPicking => _completion is not null;

    public Task<WindowReference?> PickAsync()
    {
        if (_completion is { } running)
        {
            return running.Task;
        }

        _completion = new TaskCompletionSource<WindowReference?>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        _target = null;
        _targetHandle = nint.Zero;
        _swallowNextRelease = false;

        _mouseProc = OnMouse;
        _keyboardProc = OnKeyboard;

        var module = NativeMethods.GetModuleHandle(null);

        _mouseHook = NativeMethods.SetWindowsHookEx(
            NativeMethods.WH_MOUSE_LL, _mouseProc, module, 0);

        _keyboardHook = NativeMethods.SetWindowsKeyboardHookEx(
            NativeMethods.WH_KEYBOARD_LL, _keyboardProc, module, 0);

        if (_mouseHook == nint.Zero)
        {
            _logger.LogWarning("No se pudo instalar el hook de ratón para señalar ventanas.");
            Finish(null);
            return _completion?.Task ?? Task.FromResult<WindowReference?>(null);
        }

        _logger.LogInformation("Elección de ventana iniciada.");

        // La ventana bajo el cursor cuenta desde el primer instante: si el usuario no mueve
        // el ratón, sin esto no se resaltaría nada y parecería que no ha pasado nada.
        if (NativeMethods.GetCursorPos(out var cursor))
        {
            UpdateTarget(cursor);
        }

        return _completion.Task;
    }

    public void Cancel()
    {
        if (_completion is not null)
        {
            Finish(null);
        }
    }

    // --------------------------------------------------------------------------- Hooks

    private nint OnMouse(int code, nint wParam, nint lParam)
    {
        if (code < 0 || _completion is null)
        {
            return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
        }

        switch ((int)wParam)
        {
            case NativeMethods.WM_MOUSEMOVE:
                if (System.Runtime.InteropServices.Marshal
                        .PtrToStructure<MSLLHOOKSTRUCT>(lParam) is { } move)
                {
                    UpdateTarget(move.pt);
                }

                break;

            case NativeMethods.WM_LBUTTONDOWN:
                if (_target is not null)
                {
                    // Se traga la pulsación: el clic es para elegir, no para pulsar dentro
                    // de la aplicación señalada. También se tragará el soltar, o quedaría un
                    // «botón levantado» suelto que algunas aplicaciones interpretan mal.
                    _swallowNextRelease = true;
                    return 1;
                }

                break;

            case NativeMethods.WM_LBUTTONUP:
                if (_swallowNextRelease)
                {
                    _swallowNextRelease = false;
                    Finish(_target);
                    return 1;
                }

                break;

            case NativeMethods.WM_RBUTTONDOWN:
                // Cancelar con el botón derecho: es el gesto que todo el mundo prueba
                // primero cuando quiere salirse de un modo así.
                Finish(null);
                return 1;
        }

        return NativeMethods.CallNextHookEx(_mouseHook, code, wParam, lParam);
    }

    private nint OnKeyboard(int code, nint wParam, nint lParam)
    {
        if (code < 0 || _completion is null)
        {
            return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
        }

        var message = (int)wParam;

        if (message is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN
            && System.Runtime.InteropServices.Marshal.ReadInt32(lParam) == NativeMethods.VK_ESCAPE)
        {
            Finish(null);
            return 1;
        }

        return NativeMethods.CallNextHookEx(_keyboardHook, code, wParam, lParam);
    }

    // -------------------------------------------------------------------------- Estado

    private void UpdateTarget(POINT point)
    {
        var hwnd = NativeMethods.WindowFromPoint(point);

        if (hwnd != nint.Zero)
        {
            // De un control hijo se sube a su ventana de nivel superior: al señalar el
            // cuerpo de un documento lo que se quiere vincular es la ventana entera.
            hwnd = NativeMethods.GetAncestor(hwnd, NativeMethods.GA_ROOTOWNER);
        }

        // Nuestras propias ventanas no cuentan, y el resaltado es una de ellas: si se
        // tomara en cuenta, el marco se estaría señalando a sí mismo y el objetivo
        // parpadearía. Se conserva el que hubiera.
        if (hwnd != nint.Zero)
        {
            NativeMethods.GetWindowThreadProcessId(hwnd, out var processId);

            if (processId == _ownProcessId)
            {
                return;
            }
        }

        if (hwnd == _targetHandle)
        {
            return;
        }

        _targetHandle = hwnd;
        _target = hwnd != nint.Zero && _scanner.IsPickable(hwnd) ? _scanner.Describe(hwnd) : null;

        TargetChanged?.Invoke(this, _target);
    }

    private void Finish(WindowReference? result)
    {
        var completion = _completion;
        _completion = null;

        if (_mouseHook != nint.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_mouseHook);
            _mouseHook = nint.Zero;
        }

        if (_keyboardHook != nint.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = nint.Zero;
        }

        _mouseProc = null;
        _keyboardProc = null;
        _target = null;
        _targetHandle = nint.Zero;

        TargetChanged?.Invoke(this, null);

        _logger.LogInformation(
            "Elección de ventana terminada: {Result}.", result?.Title ?? "cancelada");

        completion?.TrySetResult(result);
    }

    public void Dispose() => Cancel();
}
