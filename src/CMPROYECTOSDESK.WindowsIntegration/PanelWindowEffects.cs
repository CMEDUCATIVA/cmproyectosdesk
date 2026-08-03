using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration.Native;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Retoques nativos de la ventana del panel (§3).
///
/// En Windows 11 bastaría con pedirle a DWM el material Mica y las esquinas redondeadas.
/// Este equipo es Windows 10 22H2, donde ninguna de las dos cosas existe, así que el
/// fondo se resuelve con la política de acento acrílica de user32 y las esquinas
/// recortando la región de la ventana. Ambas rutas degradan solas si algo no está.
/// </summary>
public sealed class PanelWindowEffects : IPanelWindowEffects
{
    private static readonly nint HwndTopMost = new(-1);
    private static readonly nint HwndNoTopMost = new(-2);

    private readonly ILogger<PanelWindowEffects> _logger;

    public PanelWindowEffects(ILogger<PanelWindowEffects> logger)
    {
        _logger = logger;
    }

    public void ApplyToolWindowStyle(nint windowHandle)
    {
        if (windowHandle == nint.Zero)
        {
            return;
        }

        var style = NativeMethods.GetWindowLongPtr(windowHandle, WindowStylesEx.GWL_EXSTYLE);
        var updated = (style | WindowStylesEx.WS_EX_TOOLWINDOW) & ~(nint)WindowStylesEx.WS_EX_APPWINDOW;

        if (NativeMethods.SetWindowLongPtr(windowHandle, WindowStylesEx.GWL_EXSTYLE, updated) == nint.Zero
            && Marshal.GetLastWin32Error() != 0)
        {
            _logger.LogWarning(
                "No se pudo marcar el panel como ventana de herramientas (error {Error}).",
                Marshal.GetLastWin32Error());
        }
    }

    public void ApplyClickThrough(nint windowHandle)
    {
        if (windowHandle == nint.Zero)
        {
            return;
        }

        // WS_EX_TRANSPARENT hace que el ratón la atraviese; WS_EX_NOACTIVATE, que no reciba
        // el foco ni aunque algo intente dárselo. Los dos juntos son lo que convierte una
        // ventana en una lámina que solo se mira.
        var style = NativeMethods.GetWindowLongPtr(windowHandle, WindowStylesEx.GWL_EXSTYLE);

        var updated = style
                      | WindowStylesEx.WS_EX_TRANSPARENT
                      | WindowStylesEx.WS_EX_NOACTIVATE
                      | WindowStylesEx.WS_EX_TOOLWINDOW;

        if (NativeMethods.SetWindowLongPtr(windowHandle, WindowStylesEx.GWL_EXSTYLE, updated) == nint.Zero
            && Marshal.GetLastWin32Error() != 0)
        {
            _logger.LogWarning(
                "No se pudo dejar el resaltado como ventana pasante (error {Error}).",
                Marshal.GetLastWin32Error());
        }
    }

    public bool TryApplyAcrylicBackdrop(nint windowHandle, ThemeSnapshot theme)
    {
        ArgumentNullException.ThrowIfNull(theme);

        if (windowHandle == nint.Zero)
        {
            return false;
        }

        if (!theme.AcrylicSupported || !theme.TransparencyEnabled)
        {
            // Repliegue explícito: se desactiva cualquier acento previo para que la vista
            // pueda pintar su fondo sólido sin que quede un rastro translúcido debajo.
            SetAccent(windowHandle, AccentState.Disabled, 0);
            return false;
        }

        // Igual que el resto del panel, el tinte sigue el modo del *sistema*: es una
        // superficie del shell y tiene que combinar con la barra de tareas, no con las
        // ventanas de aplicación.
        var tint = theme.IsSystemDarkMode
            ? BuildTint(0x20, 0x20, 0x20, 0xC0)
            : BuildTint(0xF3, 0xF3, 0xF3, 0xC0);

        return SetAccent(windowHandle, AccentState.EnableAcrylicBlurBehind, tint);
    }

    public void ApplyRoundedCorners(nint windowHandle, int widthPx, int heightPx, int radiusPx)
    {
        if (windowHandle == nint.Zero || widthPx <= 0 || heightPx <= 0)
        {
            return;
        }

        // CreateRoundRectRgn usa un rectángulo exclusivo por la derecha y por abajo: sin el
        // +1 se pierde la última fila y la última columna de píxeles.
        var region = NativeMethods.CreateRoundRectRgn(
            0, 0, widthPx + 1, heightPx + 1, radiusPx * 2, radiusPx * 2);

        if (region == nint.Zero)
        {
            _logger.LogDebug("CreateRoundRectRgn falló; el panel se queda con esquinas rectas.");
            return;
        }

        // Tras SetWindowRgn la región pertenece al sistema: destruirla aquí sería un error.
        if (NativeMethods.SetWindowRgn(windowHandle, region, redraw: true) == 0)
        {
            NativeMethods.DeleteObject(region);
            _logger.LogDebug("SetWindowRgn falló; el panel se queda con esquinas rectas.");
        }
    }

    public void ClearRoundedCorners(nint windowHandle)
    {
        if (windowHandle == nint.Zero)
        {
            return;
        }

        // Una región nula devuelve la ventana a su forma completa; el sistema libera la
        // anterior por su cuenta.
        NativeMethods.SetWindowRgn(windowHandle, nint.Zero, redraw: true);
    }

    public void PlaceWindow(nint windowHandle, WindowRect physicalBounds, bool topMost)
    {
        if (windowHandle == nint.Zero)
        {
            return;
        }

        var flags = SetWindowPosFlags.SWP_NOACTIVATE;

        if (!NativeMethods.SetWindowPos(
                windowHandle,
                topMost ? HwndTopMost : HwndNoTopMost,
                physicalBounds.Left,
                physicalBounds.Top,
                physicalBounds.Width,
                physicalBounds.Height,
                flags))
        {
            _logger.LogWarning(
                "SetWindowPos falló al colocar el panel (error {Error}).", Marshal.GetLastWin32Error());
        }
    }

    private bool SetAccent(nint windowHandle, int accentState, int tint)
    {
        var policy = new ACCENTPOLICY
        {
            AccentState = accentState,

            // El bit 2 extiende el efecto a los cuatro bordes de la ventana.
            AccentFlags = accentState == AccentState.Disabled ? 0 : 2,
            GradientColor = tint,
            AnimationId = 0,
        };

        var size = Marshal.SizeOf<ACCENTPOLICY>();
        var buffer = Marshal.AllocHGlobal(size);

        try
        {
            Marshal.StructureToPtr(policy, buffer, fDeleteOld: false);

            var data = new WINDOWCOMPOSITIONATTRIBDATA
            {
                Attribute = WindowCompositionAttribute.AccentPolicy,
                Data = buffer,
                SizeOfData = size,
            };

            var result = NativeMethods.SetWindowCompositionAttribute(windowHandle, ref data);
            if (result == 0)
            {
                _logger.LogDebug(
                    "SetWindowCompositionAttribute no aplicó el efecto (estado {State}); se usará fondo sólido.",
                    accentState);
                return false;
            }

            return accentState != AccentState.Disabled;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "El fondo acrílico no está disponible; se usará fondo sólido.");
            return false;
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }

    /// <summary>El color del acento se pasa en formato AABBGGRR, no en ARGB.</summary>
    private static int BuildTint(byte r, byte g, byte b, byte alpha) =>
        unchecked((int)((uint)(alpha << 24) | (uint)(b << 16) | (uint)(g << 8) | r));
}
