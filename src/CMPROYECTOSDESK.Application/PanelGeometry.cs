using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application;

/// <summary>
/// Cálculo de la posición del panel y de la zona sensible del borde (§17).
///
/// Va aparte de la vista y sin dependencias de WPF a propósito: es la parte donde se
/// mezclan monitores, escalado y bordes, o sea justo donde se cuelan los errores de DPI,
/// y así se puede probar con las cuatro escalas del §29 sin abrir una ventana.
/// </summary>
public static class PanelGeometry
{
    /// <summary>Ancho mínimo del panel en unidades independientes del dispositivo.</summary>
    public const double MinimumWidth = 220;

    /// <summary>Ancho máximo del panel, para que no se coma media pantalla.</summary>
    public const double MaximumWidth = 720;

    /// <summary>
    /// Rectángulo del panel en píxeles físicos. Se apoya en el área de trabajo y no en los
    /// límites completos del monitor, así el panel no se solapa con la barra de tareas
    /// cualquiera que sea el borde en el que esté acoplada.
    /// </summary>
    public static WindowRect CalculatePanelBounds(MonitorInfo monitor, PanelEdge edge, double panelWidthDip)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        var width = Math.Clamp(panelWidthDip, MinimumWidth, MaximumWidth);
        var area = monitor.WorkArea;

        // El ancho se expresa en unidades lógicas y se convierte con la escala del monitor
        // que va a mostrarlo: a 150 % un panel de 320 ocupa 480 píxeles reales.
        var widthPx = (int)Math.Round(width * monitor.DpiScale, MidpointRounding.AwayFromZero);
        widthPx = Math.Min(widthPx, Math.Max(1, area.Width));

        var left = edge == PanelEdge.Left ? area.Left : area.Right - widthPx;

        return new WindowRect(left, area.Top, left + widthPx, area.Bottom);
    }

    /// <summary>
    /// Franja del borde que dispara la aparición. Se calcula sobre los límites completos
    /// del monitor —no sobre el área de trabajo— porque el usuario empuja el ratón contra
    /// el canto físico de la pantalla, barra de tareas incluida.
    /// </summary>
    public static WindowRect CalculateHotZone(MonitorInfo monitor, PanelEdge edge, int hotZoneWidth)
    {
        ArgumentNullException.ThrowIfNull(monitor);

        var width = Math.Clamp(hotZoneWidth, 1, 64);
        var bounds = monitor.Bounds;

        var left = edge == PanelEdge.Left ? bounds.Left : bounds.Right - width;

        return new WindowRect(left, bounds.Top, left + width, bounds.Bottom);
    }

    /// <summary>Comprobación de contención con el borde derecho e inferior excluidos.</summary>
    public static bool Contains(WindowRect rect, ScreenPoint point) =>
        point.X >= rect.Left && point.X < rect.Right &&
        point.Y >= rect.Top && point.Y < rect.Bottom;

    /// <summary>
    /// Desplazamiento inicial de la animación de entrada, en unidades lógicas: el panel
    /// entra desde fuera de la pantalla, por su propio borde.
    /// </summary>
    public static double HiddenOffset(PanelEdge edge, double panelWidthDip)
    {
        var width = Math.Clamp(panelWidthDip, MinimumWidth, MaximumWidth);
        return edge == PanelEdge.Left ? -width : width;
    }
}
