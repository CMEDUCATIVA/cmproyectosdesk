using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Panel;

/// <summary>
/// Las vistas previas en vivo del panel (§16): quién se enseña, cuándo y dónde.
///
/// La regla es corta: **si la fila no tiene ventana viva, no se enseña nada**. Ni ficha de
/// texto, ni rectángulo vacío. La burbuja existe para reconocer de un vistazo lo que hay
/// dentro de una ventana; si no hay ventana, no hay nada que reconocer.
///
/// El retardo tampoco es un capricho: sin él, recorrer el árbol con el ratón dispararía una
/// burbuja por fila. Con él, hay que querer verla.
/// </summary>
public sealed class ThumbnailBubbles : IDisposable
{
    private readonly IWindowThumbnails _thumbnails;
    private readonly IWindowController _windows;
    private readonly IMonitorService _monitors;
    private readonly ISettingsService _settings;
    private readonly ILogger<ThumbnailBubbles> _logger;
    private readonly DispatcherTimer _timer;
    private readonly DispatcherTimer _hideTimer;

    private ThumbnailBubbleWindow? _bubble;
    private PendingBubble? _pending;
    private bool _pointerOverBubble;
    private bool _disposed;

    public ThumbnailBubbles(
        IWindowThumbnails thumbnails,
        IWindowController windows,
        IMonitorService monitors,
        ISettingsService settings,
        ILogger<ThumbnailBubbles> logger)
    {
        _thumbnails = thumbnails;
        _windows = windows;
        _monitors = monitors;
        _settings = settings;
        _logger = logger;

        _timer = new DispatcherTimer(DispatcherPriority.Normal);
        _timer.Tick += OnTimerTick;

        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal) { Interval = GraceBeforeHiding };
        _hideTimer.Tick += OnHideTick;
    }

    /// <summary>Ancho fijo de la burbuja. El alto lo decide la proporción de cada ventana.</summary>
    private const double BubbleWidth = 280;

    /// <summary>
    /// Separación entre el panel y la burbuja: ninguna.
    ///
    /// Estaba en ocho píxeles, y esos ocho píxeles eran de escritorio: al ir con el ratón del
    /// panel a la burbuja se pasaba por encima de lo que hubiera detrás, el árbol se daba por
    /// abandonado y la burbuja se cerraba antes de llegar. Pegada al panel, el recorrido no
    /// sale nunca de una superficie nuestra.
    /// </summary>
    private const int Gap = 0;

    /// <summary>
    /// Lo que se espera antes de retirar la burbuja cuando el ratón sale de la fila.
    ///
    /// Es el tiempo de cruzar de una ventana a otra. Sin él, salir del árbol la cerraba en el
    /// acto y no había forma de llegar a pulsarla.
    /// </summary>
    private static readonly TimeSpan GraceBeforeHiding = TimeSpan.FromMilliseconds(250);

    /// <summary>
    /// Anuncia que el ratón está sobre una fila con ventana viva. La burbuja aparecerá si el
    /// ratón sigue ahí cuando pase el retardo.
    /// </summary>
    public void Schedule(nint source, string title, WindowRect row, WindowRect panel)
    {
        if (_disposed || !_settings.Current.ShowLiveThumbnails)
        {
            return;
        }

        // Si ya se estaba enseñando esa misma ventana, no se hace nada: reprogramar el
        // temporizador en cada movimiento del ratón haría que la burbuja no llegara a salir
        // nunca mientras la mano tiembla sobre la fila.
        if (_pending is { } current && current.Source == source && _bubble?.IsVisible == true)
        {
            return;
        }

        _pending = new PendingBubble(source, title, row, panel);

        _timer.Stop();
        _timer.Interval = TimeSpan.FromMilliseconds(
            Math.Clamp(_settings.Current.ThumbnailDelayMs, 100, 3000));

        _timer.Start();
    }

    /// <summary>El ratón ha salido de la fila: se cancela la espera y se retira la burbuja.</summary>
    public void Cancel()
    {
        _timer.Stop();
        _pending = null;

        if (_pointerOverBubble)
        {
            // Con el ratón encima de la burbuja no se retira: es lo que permite pulsarla.
            return;
        }

        // No se retira en el acto: se le da al ratón el tiempo justo de cruzar del árbol a la
        // burbuja. Si llega, el temporizador se para al entrar; si no, se cierra sola.
        _hideTimer.Stop();
        _hideTimer.Start();
    }

    private void OnHideTick(object? sender, EventArgs e)
    {
        _hideTimer.Stop();

        if (!_pointerOverBubble)
        {
            HideNow();
        }
    }

    /// <summary>
    /// El cursor está dentro de la burbuja. Lo pregunta el controlador del panel para no
    /// esconderlo mientras el usuario va a pulsarla.
    /// </summary>
    public bool Contains(ScreenPoint point)
    {
        if (_bubble is not { IsVisible: true } bubble)
        {
            return false;
        }

        var rect = BubbleBounds(bubble);

        return point.X >= rect.Left && point.X <= rect.Right
            && point.Y >= rect.Top && point.Y <= rect.Bottom;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;
        _hideTimer.Stop();
        _hideTimer.Tick -= OnHideTick;

        HideNow();
        _bubble?.Close();
        _bubble = null;
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        _timer.Stop();

        if (_pending is not { } pending || _disposed)
        {
            return;
        }

        try
        {
            Show(pending);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo enseñar la vista previa.");
            HideNow();
        }
    }

    private void Show(PendingBubble pending)
    {
        var bubble = _bubble ??= CreateBubble();

        var height = bubble.Prepare(pending.Source, pending.Title, BubbleWidth);

        if (height is null)
        {
            // El compositor no ha aceptado la ventana. Se cumple la regla: no se enseña nada.
            HideNow();
            return;
        }

        var scale = ScaleOf(pending.Panel);
        var widthInPixels = (int)Math.Round(BubbleWidth * scale);
        var heightInPixels = (int)Math.Round(height.Value * scale);

        var (left, top) = Place(pending, widthInPixels, heightInPixels);

        bubble.Left = left / scale;
        bubble.Top = top / scale;

        bubble.Show();

        // La miniatura se coloca cuando la ventana ya está medida: antes, el hueco reservado
        // todavía no tiene tamaño y el compositor la dibujaría en un rectángulo vacío.
        bubble.Dispatcher.BeginInvoke(
            DispatcherPriority.Loaded, new Action(bubble.PlaceThumbnail));
    }

    private ThumbnailBubbleWindow CreateBubble()
    {
        var bubble = new ThumbnailBubbleWindow(_thumbnails);

        bubble.MouseEnter += (_, _) =>
        {
            _pointerOverBubble = true;
            _hideTimer.Stop();
        };

        bubble.MouseLeave += (_, _) =>
        {
            _pointerOverBubble = false;
            HideNow();
        };

        bubble.Activated += (_, _) =>
        {
            var source = bubble.SourceWindow;
            HideNow();

            if (source != 0)
            {
                _windows.BringToFront(source);
            }
        };

        return bubble;
    }

    private void HideNow()
    {
        _pointerOverBubble = false;

        if (_bubble is null)
        {
            return;
        }

        _bubble.Detach();
        _bubble.Hide();
    }

    /// <summary>
    /// Dónde cae la burbuja: al lado del panel por el lado que haya sitio, y centrada con la
    /// fila sin salirse de la pantalla.
    /// </summary>
    private (int Left, int Top) Place(PendingBubble pending, int width, int height)
    {
        var monitor = _monitors.GetMonitorFromPoint(pending.Panel.Left + 1, pending.Row.Top + 1)
                      ?? _monitors.GetPrimaryMonitor();

        var area = monitor.WorkArea;

        // El panel puede estar acoplado a la izquierda o a la derecha; la burbuja sale por el
        // lado contrario al borde en el que vive.
        var right = pending.Panel.Right + Gap;
        var left = right + width <= area.Right ? right : pending.Panel.Left - Gap - width;

        left = Math.Clamp(left, area.Left, Math.Max(area.Left, area.Right - width));

        var centred = pending.Row.Top + ((pending.Row.Bottom - pending.Row.Top) / 2) - (height / 2);
        var top = Math.Clamp(centred, area.Top, Math.Max(area.Top, area.Bottom - height));

        return (left, top);
    }

    private double ScaleOf(WindowRect panel)
    {
        var monitor = _monitors.GetMonitorFromPoint(panel.Left + 1, panel.Top + 1)
                      ?? _monitors.GetPrimaryMonitor();

        return monitor.DpiScale <= 0 ? 1 : monitor.DpiScale;
    }

    private WindowRect BubbleBounds(ThumbnailBubbleWindow bubble)
    {
        var scale = ScaleOf(new WindowRect(
            (int)bubble.Left, (int)bubble.Top, (int)bubble.Left + 1, (int)bubble.Top + 1));

        return new WindowRect(
            (int)Math.Round(bubble.Left * scale),
            (int)Math.Round(bubble.Top * scale),
            (int)Math.Round((bubble.Left + bubble.Width) * scale),
            (int)Math.Round((bubble.Top + bubble.Height) * scale));
    }

    private readonly record struct PendingBubble(
        nint Source, string Title, WindowRect Row, WindowRect Panel);
}
