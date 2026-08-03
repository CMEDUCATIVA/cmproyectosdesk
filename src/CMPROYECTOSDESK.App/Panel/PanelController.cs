using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.App.Theming;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Panel;

/// <summary>
/// Gobierna cuándo y dónde se muestra el panel (§2, §17).
///
/// Toda la lógica de visibilidad vive aquí y no repartida por la vista: el borde, el
/// atajo, la bandeja y el botón de fijar acaban llamando a los mismos tres métodos
/// —<see cref="Show"/>, <see cref="Hide"/> y <see cref="Toggle"/>—, de modo que no puede
/// haber dos caminos que dejen el panel en estados distintos.
/// </summary>
public sealed class PanelController : IDisposable
{
    /// <summary>Radio de las esquinas en unidades lógicas.</summary>
    private const int CornerRadiusDip = 8;

    /// <summary>
    /// Intervalo mínimo entre recolocaciones durante el arrastre del ancho. Unos 120 pasos
    /// por segundo: más que suficiente para que se vea continuo en una pantalla de 60 Hz.
    /// </summary>
    private const long ResizeThrottleMs = 8;

    private readonly PanelWindow _window;
    private readonly ISettingsService _settings;
    private readonly IMonitorService _monitors;
    private readonly IEdgeActivationService _edge;
    private readonly IGlobalHotkeyService _hotkeys;
    private readonly IPanelWindowEffects _effects;
    private readonly ThemeService _theme;
    private readonly DialogService _dialogs;
    private readonly IStartupRegistration _startup;
    private readonly ILogger<PanelController> _logger;

    private readonly DispatcherTimer _showTimer;
    private readonly DispatcherTimer _hideTimer;
    private readonly ThumbnailBubbles _bubbles;

    private nint _handle;
    private bool _initialized;
    private bool _disposed;
    private bool _visible;
    private bool _trackingCursor;

    private MonitorInfo _monitor = null!;
    private WindowRect _panelBounds;
    private WindowRect _hotZone;

    private bool _isResizing;
    private double _draftWidth;
    private long _lastResizeTick;
    private bool _hotkeyRegistered;

    public PanelController(
        PanelWindow window,
        ISettingsService settings,
        IMonitorService monitors,
        IEdgeActivationService edge,
        IGlobalHotkeyService hotkeys,
        IPanelWindowEffects effects,
        ThemeService theme,
        DialogService dialogs,
        IStartupRegistration startup,
        ThumbnailBubbles bubbles,
        ILogger<PanelController> logger)
    {
        _window = window;
        _settings = settings;
        _monitors = monitors;
        _edge = edge;
        _hotkeys = hotkeys;
        _effects = effects;
        _theme = theme;
        _dialogs = dialogs;
        _startup = startup;
        _bubbles = bubbles;
        _logger = logger;

        _showTimer = new DispatcherTimer(DispatcherPriority.Normal);
        _showTimer.Tick += OnShowTimerTick;

        _hideTimer = new DispatcherTimer(DispatcherPriority.Normal);
        _hideTimer.Tick += OnHideTimerTick;
    }

    /// <summary>El panel está fijado y no se oculta al salir el cursor (§2).</summary>
    public bool IsPinned { get; private set; }

    /// <summary>
    /// Resumen legible de cómo se abre el panel en esta máquina. Es lo que se muestra al
    /// arrancar: sin él, una aplicación que nace invisible es indistinguible de una que
    /// no ha arrancado.
    /// </summary>
    public string ActivationSummary { get; private set; } = string.Empty;

    public void Initialize()
    {
        if (_initialized)
        {
            return;
        }

        // EnsureHandle crea la ventana nativa sin mostrarla: hace falta un handle real para
        // el tema, el atajo global y los efectos, pero el panel debe arrancar oculto.
        _handle = new WindowInteropHelper(_window).EnsureHandle();

        _effects.ApplyToolWindowStyle(_handle);
        _theme.Start(_handle);
        _theme.Applied += OnThemeApplied;

        _window.PinToggled += (_, _) => TogglePin();
        _window.ExitRequested += (_, _) => System.Windows.Application.Current.Shutdown();
        _window.Deactivated += OnWindowDeactivated;
        _window.ResizeDragging += OnResizeDragging;
        _window.ResizeCompleted += OnResizeCompleted;
        _window.SettingsRequested += OnSettingsRequested;

        // El árbol lo crea el XAML de la ventana, así que no puede recibir nada por
        // constructor: se le entrega aquí quien sabe enseñar las vistas previas.
        _window.TreeExplorer.UseThumbnails(_bubbles);

        _settings.SettingsChanged += OnSettingsChanged;
        _monitors.MonitorsChanged += OnMonitorsChanged;
        _edge.HotZoneEntered += OnHotZoneEntered;
        _hotkeys.Pressed += OnHotkeyPressed;

        ApplySettings(_settings.Current);

        IsPinned = _settings.Current.Mode == PanelMode.Pinned;
        _window.SetPinned(IsPinned);

        _initialized = true;
        _logger.LogInformation("Panel inicializado en {Device}.", _monitor.DeviceName);

        if (IsPinned)
        {
            Show();
        }
    }

    public void Show()
    {
        if (_disposed)
        {
            return;
        }

        _showTimer.Stop();
        _hideTimer.Stop();

        var settings = _settings.Current;
        var hiddenOffset = PanelGeometry.HiddenOffset(settings.Edge, settings.PanelWidth);
        var from = hiddenOffset;

        if (_visible)
        {
            // Ya estaba a la vista: se continúa desde donde esté la animación en curso para
            // que no dé un salto.
            from = _window.CurrentSlideOffset;
            _effects.PlaceWindow(_handle, _panelBounds, topMost: true);
        }
        else
        {
            // Colocar antes de mostrar evita el parpadeo en la posición anterior; volver a
            // colocar después es necesario porque WPF reposiciona la ventana al mostrarla.
            _effects.PlaceWindow(_handle, _panelBounds, topMost: true);
            _window.SetSlideOffset(hiddenOffset);
            _window.Show();
            _effects.PlaceWindow(_handle, _panelBounds, topMost: true);

            ApplyWindowEffects();
        }

        _visible = true;
        StartCursorTracking();
        _logger.LogDebug("Panel mostrado en {Bounds}.", _panelBounds);

        // Los estados se recalculan al abrir el panel y no en segundo plano continuo: el
        // usuario solo puede verlos cuando el panel está a la vista, así que comprobarlos
        // mientras está oculto sería gastar por nada (§30).
        _ = _window.TreeViewModel.RefreshStatesAsync();

        var duration = _theme.Current.AnimationsEnabled
            ? TimeSpan.FromMilliseconds(Math.Clamp(settings.AnimationMs, 0, 2000))
            : TimeSpan.Zero;

        _window.AnimateSlide(from, 0, duration);
    }

    public void Hide()
    {
        if (!_visible || IsPinned)
        {
            return;
        }

        _showTimer.Stop();
        _hideTimer.Stop();
        StopCursorTracking();

        // La vista previa se va con el panel: dejarla flotando sola en mitad de la pantalla
        // sería un cartel sin dueño.
        _bubbles.Cancel();

        var settings = _settings.Current;
        var hiddenOffset = PanelGeometry.HiddenOffset(settings.Edge, settings.PanelWidth);
        var duration = _theme.Current.AnimationsEnabled
            ? TimeSpan.FromMilliseconds(Math.Clamp(settings.AnimationMs, 0, 2000))
            : TimeSpan.Zero;

        _visible = false;

        _window.AnimateSlide(0, hiddenOffset, duration, () =>
        {
            // Entre el inicio y el final de la animación el usuario puede haber vuelto a
            // abrir el panel; en ese caso no hay que esconder nada.
            if (!_visible)
            {
                _window.Hide();
            }
        });
    }

    public void Toggle()
    {
        if (_visible)
        {
            if (IsPinned)
            {
                // Con el panel fijado, el atajo lo suelta y lo esconde: es la forma rápida
                // de quitarlo de en medio sin ir a los ajustes.
                IsPinned = false;
                _window.SetPinned(false);
            }

            Hide();
        }
        else
        {
            Show();
        }
    }

    public void TogglePin()
    {
        IsPinned = !IsPinned;
        _window.SetPinned(IsPinned);
        _logger.LogInformation("Panel {State}.", IsPinned ? "fijado" : "desfijado");

        if (IsPinned)
        {
            Show();
        }
        else
        {
            EvaluateCursorPosition(_edge.GetCursorPosition());
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _showTimer.Stop();
        _hideTimer.Stop();
        _showTimer.Tick -= OnShowTimerTick;
        _hideTimer.Tick -= OnHideTimerTick;

        _theme.Applied -= OnThemeApplied;
        _settings.SettingsChanged -= OnSettingsChanged;
        _monitors.MonitorsChanged -= OnMonitorsChanged;
        _edge.HotZoneEntered -= OnHotZoneEntered;
        _hotkeys.Pressed -= OnHotkeyPressed;
        StopCursorTracking();

        _disposed = true;
    }

    // ------------------------------------------------------------------ Configuración

    private void ApplySettings(ApplicationSettings settings)
    {
        _monitor = _monitors.GetMonitorOrPrimary(settings.MonitorDeviceName);
        _draftWidth = settings.PanelWidth;
        _panelBounds = PanelGeometry.CalculatePanelBounds(_monitor, settings.Edge, settings.PanelWidth);
        _hotZone = PanelGeometry.CalculateHotZone(_monitor, settings.Edge, settings.HotZoneWidth);
        _window.SetResizeGripEdge(settings.Edge);

        _showTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(settings.ShowDelayMs, 0, 5000));
        _hideTimer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(settings.HideDelayMs, 0, 10000));

        // En modo flotante el borde no dispara nada: el panel solo responde al atajo.
        var edgeEnabled = settings.EdgeActivationEnabled && settings.Mode != PanelMode.Floating;

        _edge.Configure(_monitor, settings.Edge, settings.HotZoneWidth);
        if (edgeEnabled)
        {
            _edge.Start();
        }
        else
        {
            _edge.Stop();
        }

        // El atajo solo se vuelve a registrar si de verdad ha cambiado. Guardar los ajustes
        // ocurre ahora también al soltar el tirador de ancho, y liberar y reclamar el atajo
        // global en cada gesto sería pedir problemas para nada.
        if (!string.Equals(_hotkeys.RegisteredGesture, settings.Hotkey, StringComparison.OrdinalIgnoreCase))
        {
            _hotkeyRegistered = _hotkeys.Register(_handle, settings.Hotkey);

            if (!_hotkeyRegistered)
            {
                _logger.LogInformation(
                    "Sin atajo global. El panel sigue disponible desde el borde y la bandeja.");
            }
        }

        ActivationSummary = BuildActivationSummary(settings, edgeEnabled, _hotkeyRegistered);

        if (_visible)
        {
            _effects.PlaceWindow(_handle, _panelBounds, topMost: true);
            ApplyWindowEffects();
        }
    }

    private static string BuildActivationSummary(
        ApplicationSettings settings, bool edgeEnabled, bool hotkeyRegistered)
    {
        var ways = new List<string>();

        if (edgeEnabled)
        {
            ways.Add($"lleva el ratón al borde {(settings.Edge == PanelEdge.Left ? "izquierdo" : "derecho")}");
        }

        if (hotkeyRegistered)
        {
            ways.Add($"pulsa {settings.Hotkey.Replace("Space", "Espacio", StringComparison.OrdinalIgnoreCase)}");
        }

        ways.Add("o haz clic en este icono");

        return string.Join(", ", ways);
    }

    private void ApplyWindowEffects()
    {
        var theme = _theme.Current;
        var acrylic = _effects.TryApplyAcrylicBackdrop(_handle, theme);

        var radius = (int)Math.Round(CornerRadiusDip * _monitor.DpiScale);
        _effects.ApplyRoundedCorners(_handle, _panelBounds.Width, _panelBounds.Height, radius);

        // El detalle técnico vive en la información emergente del título: sirve para
        // diagnosticar sin ocupar una línea de la cabecera.
        _window.SetDiagnostics(
            $"Tema {(ThemeService.ShouldUseDarkChrome(theme) ? "oscuro" : "claro")} de Windows · " +
            $"{(acrylic ? "fondo acrílico" : "fondo sólido")} · " +
            $"{_monitor.DeviceName} al {_monitor.DpiScale * 100:0} %");
    }

    // -------------------------------------------------------------------- Eventos

    private void OnHotZoneEntered(object? sender, EventArgs e)
    {
        _logger.LogDebug("Cursor en la zona sensible del borde.");

        if (_visible || IsPinned || _disposed)
        {
            return;
        }

        if (_showTimer.Interval <= TimeSpan.Zero)
        {
            Show();
            return;
        }

        _showTimer.Start();
    }

    /// <summary>Abre los ajustes y aplica lo que el usuario confirme (§24).</summary>
    private async void OnSettingsRequested(object? sender, EventArgs e)
    {
        // El panel se fija mientras el diálogo está abierto: sin esto, al volver de los
        // ajustes el usuario se encontraría el panel escondido.
        var wasPinned = IsPinned;
        IsPinned = true;

        try
        {
            var updated = _dialogs.AskForSettings(_settings.Current, _monitors, _startup, _hotkeys);

            if (updated is not null)
            {
                await _settings.SaveAsync(updated).ConfigureAwait(true);
                _logger.LogInformation("Ajustes actualizados desde el panel.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudieron guardar los ajustes.");
        }
        finally
        {
            IsPinned = wasPinned || _settings.Current.Mode == PanelMode.Pinned;
            _window.SetPinned(IsPinned);
        }
    }

    // ------------------------------------------------------- Ancho ajustable (§2)

    /// <summary>
    /// Recalcula el ancho mientras el usuario arrastra el tirador.
    ///
    /// El ancho se deduce de la posición física del cursor y no de los incrementos que
    /// reporta el tirador: como la ventana se está redimensionando bajo el ratón, el propio
    /// tirador se mueve con ella y acumular sus deltas iría desviándose. La posición del
    /// cursor, en cambio, es un dato absoluto.
    /// </summary>
    private void OnResizeDragging(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        if (!_isResizing)
        {
            BeginResize();
        }

        _hideTimer.Stop();

        // El tirador emite un evento por cada mensaje de movimiento del ratón, que llegan
        // muy por encima de la tasa de refresco. Sin este límite se recolocaría la ventana
        // varias veces por fotograma, trabajo que nadie llega a ver.
        var now = Environment.TickCount64;
        if (now - _lastResizeTick < ResizeThrottleMs)
        {
            return;
        }

        _lastResizeTick = now;

        var cursor = _edge.GetCursorPosition();
        var area = _monitor.WorkArea;

        var widthPx = _settings.Current.Edge == PanelEdge.Left
            ? cursor.X - area.Left
            : area.Right - cursor.X;

        var widthDip = Math.Clamp(
            widthPx / _monitor.DpiScale,
            PanelGeometry.MinimumWidth,
            PanelGeometry.MaximumWidth);

        // Se redondea a píxeles enteros para que el panel no tiemble entre valores
        // fraccionarios mientras se arrastra.
        widthDip = Math.Round(widthDip);

        if (Math.Abs(widthDip - _draftWidth) < 1)
        {
            return;
        }

        _draftWidth = widthDip;
        _panelBounds = PanelGeometry.CalculatePanelBounds(_monitor, _settings.Current.Edge, widthDip);

        // Durante el arrastre esto es lo único que se toca: ni acrílico ni región de
        // esquinas. Los dos se restablecen al soltar.
        _effects.PlaceWindow(_handle, _panelBounds, topMost: true);

        // El ancho se informa en la línea de estado del árbol, que es donde el usuario ya
        // mira para las confirmaciones. La cabecera se queda solo con el nombre.
        _window.TreeViewModel.StatusMessage = $"Ancho: {widthDip:0} px — suelta para guardarlo";
    }

    /// <summary>
    /// Prepara la ventana para redimensionarse con fluidez.
    ///
    /// Se quita el recorte de esquinas mientras dura el gesto y se devuelve al soltar.
    /// Medido sobre este equipo, reconstruir la región en cada paso costaba ~1 ms de los
    /// ~4,3 ms que tardaba un paso completo: casi una cuarta parte del tiempo se iba en
    /// recortar un marco que el usuario no llega a ver mientras arrastra.
    ///
    /// El acrílico, en cambio, se deja puesto: la misma medición lo descartó como causa
    /// —3,37 ms con él frente a 3,43 ms sin él, dentro del margen de ruido— y apagarlo solo
    /// aportaba un parpadeo de opacidad al empezar y terminar el arrastre.
    /// </summary>
    private void BeginResize()
    {
        _isResizing = true;
        _effects.ClearRoundedCorners(_handle);
    }

    /// <summary>Guarda el ancho elegido al soltar el tirador, para que se recuerde (§2, §24).</summary>
    private async void OnResizeCompleted(object? sender, EventArgs e)
    {
        _isResizing = false;

        if (_disposed || Math.Abs(_draftWidth - _settings.Current.PanelWidth) < 1)
        {
            ApplyWindowEffects();
            return;
        }

        var updated = _settings.Current;
        updated.PanelWidth = _draftWidth;

        try
        {
            await _settings.SaveAsync(updated).ConfigureAwait(true);
            _logger.LogInformation("Ancho del panel guardado: {Width} px.", _draftWidth);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo guardar el ancho del panel.");
        }

        ApplyWindowEffects();
        EvaluateCursorPosition(_edge.GetCursorPosition());
    }

    private void OnHotkeyPressed(object? sender, EventArgs e)
    {
        _logger.LogDebug("Atajo global pulsado.");
        Toggle();

        if (_visible)
        {
            // A diferencia de la apertura por borde, aquí el usuario viene del teclado:
            // se activa la ventana para que pueda seguir navegando sin tocar el ratón.
            _window.Activate();
        }
    }

    private void OnShowTimerTick(object? sender, EventArgs e)
    {
        _showTimer.Stop();

        // Se vuelve a comprobar la posición: si el cursor solo pasaba de largo por el
        // borde, el panel no debe aparecer cuando vence el retardo.
        if (PanelGeometry.Contains(_hotZone, _edge.GetCursorPosition()))
        {
            Show();
        }
    }

    private void OnHideTimerTick(object? sender, EventArgs e)
    {
        _hideTimer.Stop();
        Hide();
    }

    private void OnCursorMoved(object? sender, ScreenPoint point) => EvaluateCursorPosition(point);

    private void EvaluateCursorPosition(ScreenPoint point)
    {
        if (!_visible || IsPinned || _disposed)
        {
            return;
        }

        // Mientras se arrastra el tirador el cursor sale del panel constantemente; ocultarlo
        // ahí sería interrumpir al usuario en mitad del gesto.
        if (_isResizing)
        {
            _hideTimer.Stop();
            return;
        }

        if (PanelGeometry.Contains(_panelBounds, point))
        {
            _hideTimer.Stop();
            return;
        }

        // La vista previa vive fuera del panel, en su propia ventanita. Sin esto, el panel se
        // escondería justo al ir a pulsarla y se llevaría la burbuja por delante.
        if (_bubbles.Contains(point))
        {
            _hideTimer.Stop();
            return;
        }

        // Con un diálogo abierto —elegir archivo, escribir una URL— el cursor sale del
        // panel pero la interacción sigue viva. Esconderlo ahí sería perder el contexto
        // justo cuando el usuario está a mitad de una tarea.
        if (_dialogs.IsModalOpen)
        {
            _hideTimer.Stop();
            return;
        }

        // Mientras el usuario esté escribiendo o navegando con el teclado dentro del panel,
        // sacar el ratón de él no puede cerrarlo.
        if (_window.IsKeyboardFocusWithin)
        {
            _hideTimer.Stop();
            return;
        }

        if (!_hideTimer.IsEnabled)
        {
            _hideTimer.Start();
        }
    }

    private void OnWindowDeactivated(object? sender, EventArgs e)
    {
        if (!_visible || IsPinned)
        {
            return;
        }

        // Perder el foco con el ratón fuera del panel es señal clara de que el usuario se
        // ha ido a otra ventana.
        EvaluateCursorPosition(_edge.GetCursorPosition());
    }

    private void OnThemeApplied(object? sender, ThemeSnapshot snapshot)
    {
        if (_handle != nint.Zero)
        {
            ApplyWindowEffects();
        }
    }

    private void OnSettingsChanged(object? sender, ApplicationSettings settings) =>
        _window.Dispatcher.Invoke(() => ApplySettings(settings));

    private void OnMonitorsChanged(object? sender, EventArgs e) =>
        _window.Dispatcher.Invoke(() =>
        {
            _logger.LogInformation("Recolocando el panel tras un cambio de pantallas.");
            ApplySettings(_settings.Current);
        });

    // --------------------------------------------------- Seguimiento del cursor

    /// <summary>
    /// El seguimiento del cursor solo está activo mientras el panel se ve. Oculto, CMPROYECTOSDESK
    /// no recibe un evento por cada movimiento del ratón, que es lo que pide el §30.
    /// </summary>
    private void StartCursorTracking()
    {
        if (_trackingCursor)
        {
            return;
        }

        _edge.CursorMoved += OnCursorMoved;
        _trackingCursor = true;
    }

    private void StopCursorTracking()
    {
        if (!_trackingCursor)
        {
            return;
        }

        _edge.CursorMoved -= OnCursorMoved;
        _trackingCursor = false;
    }
}
