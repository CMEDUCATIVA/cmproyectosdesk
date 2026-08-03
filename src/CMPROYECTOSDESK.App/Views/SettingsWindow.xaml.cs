using System.Diagnostics;
using System.Windows;
using CMPROYECTOSDESK.Application;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Panel de ajustes (§2, §13, §17, §20, §24).
///
/// Nada se aplica hasta pulsar «Guardar»: los ajustes tocan el comportamiento del borde, el
/// atajo global y el arranque del sistema, y cambiarlos en vivo mientras el usuario mueve
/// un deslizador daría una experiencia errática.
///
/// La única excepción es el arranque con Windows, que se escribe en el registro al guardar
/// y se vuelve a leer de ahí: si Windows rechaza el cambio, la casilla refleja la realidad
/// en vez de lo que el usuario pidió.
/// </summary>
public partial class SettingsWindow : Window
{
    private readonly IMonitorService _monitors;
    private readonly IStartupRegistration _startup;
    private readonly IGlobalHotkeyService _hotkeys;
    private readonly Services.EnvironmentSessionService _environment;

    public SettingsWindow(
        ApplicationSettings current,
        IMonitorService monitors,
        IStartupRegistration startup,
        IGlobalHotkeyService hotkeys,
        Services.EnvironmentSessionService environment)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(monitors);
        ArgumentNullException.ThrowIfNull(startup);
        ArgumentNullException.ThrowIfNull(hotkeys);
        ArgumentNullException.ThrowIfNull(environment);

        InitializeComponent();

        _monitors = monitors;
        _startup = startup;
        _hotkeys = hotkeys;
        _environment = environment;

        DataPathText.Text = $"Tu jerarquía y tus ajustes se guardan en:\n{CMPROYECTOSDESKPaths.DataDirectory}";

        LoadMonitors();
        Load(current);
    }

    /// <summary>Ajustes resultantes. Solo tiene valor si el diálogo se aceptó.</summary>
    public ApplicationSettings? Result { get; private set; }

    private void LoadMonitors()
    {
        var items = new List<MonitorChoice>
        {
            new(null, "Monitor principal (el que Windows tenga marcado)"),
        };

        items.AddRange(_monitors.GetMonitors().Select(m => new MonitorChoice(
            m.DeviceName,
            $"{m.DeviceName}  ·  {m.Bounds.Width}×{m.Bounds.Height}  ·  {m.DpiScale * 100:0} %" +
            (m.IsPrimary ? "  (principal)" : string.Empty))));

        MonitorBox.ItemsSource = items;
    }

    private void Load(ApplicationSettings settings)
    {
        EdgeBox.SelectedIndex = settings.Edge == PanelEdge.Left ? 0 : 1;
        ModeBox.SelectedIndex = (int)settings.Mode;

        var monitors = (List<MonitorChoice>)MonitorBox.ItemsSource;
        var index = monitors.FindIndex(m => m.DeviceName == settings.MonitorDeviceName);
        MonitorBox.SelectedIndex = index >= 0 ? index : 0;

        WidthSlider.Value = Math.Clamp(
            settings.PanelWidth, PanelGeometry.MinimumWidth, PanelGeometry.MaximumWidth);

        EdgeActivationBox.IsChecked = settings.EdgeActivationEnabled;
        HotZoneSlider.Value = Math.Clamp(settings.HotZoneWidth, 2, 10);
        ShowDelaySlider.Value = Math.Clamp(settings.ShowDelayMs, 0, 1000);
        HideDelaySlider.Value = Math.Clamp(settings.HideDelayMs, 0, 3000);
        AnimationSlider.Value = Math.Clamp(settings.AnimationMs, 0, 600);
        LiveThumbnailsBox.IsChecked = settings.ShowLiveThumbnails;
        ThumbnailDelaySlider.Value = Math.Clamp(settings.ThumbnailDelayMs, 100, 1500);
        HotkeyBox.Text = settings.Hotkey;

        EnvironmentUrlBox.Text = settings.EnvironmentUrl;
        EnvironmentProjectBox.Text = settings.EnvironmentProject;
        RefreshSessionState();

        UseCustomColorsBox.IsChecked = settings.UseCustomColors;
        HeaderColorField.SetColor(settings.HeaderColor);
        BodyColorField.SetColor(settings.BodyColor);
        TextColorField.SetColor(settings.TextColor);

        // Vacío significa «el color de énfasis de Windows»; se muestra el actual como
        // punto de partida para que el usuario vea de dónde parte.
        AccentColorField.SetColor(settings.AccentColorOverride.Length > 0
            ? settings.AccentColorOverride
            : "#FF0078D4");

        OpacitySlider.Value = Math.Clamp(settings.PanelOpacityPercent, 60, 100);
        UpdateCustomColorsState();

        // El estado real manda sobre el guardado: el usuario puede haber quitado CMPROYECTOSDESK del
        // arranque desde el Administrador de tareas sin pasar por aquí.
        StartWithWindowsBox.IsChecked = _startup.IsRegistered();
        StartupPolicyBox.SelectedIndex = (int)settings.StartupPolicy;

        OpenBehaviorBox.SelectedIndex = (int)settings.DefaultOpenBehavior;
        CloseTimeoutSlider.Value = Math.Clamp(settings.GracefulCloseTimeoutSeconds, 1, 60);
        AllowForceCloseBox.IsChecked = settings.AllowForceClose;
        AutoSaveBox.SelectedIndex = AutoSaveIndexOf(settings.AutoSaveMinutes);
        ConvertLinksBox.IsChecked = settings.ConvertLinksToSaved;

        UpdateAllLabels();
    }

    /// <summary>Refleja si hay sesión guardada del entorno y dónde está.</summary>
    private void RefreshSessionState()
    {
        var open = _environment.HasSession;

        SessionStateText.Text = open
            ? $"Hay una sesión guardada en:\n{_environment.UserDataFolder}"
            : "No hay ninguna sesión guardada. Se pedirá al entrar en el entorno común de datos.";

        SignOutButton.IsEnabled = open;
    }

    private void OnSignOutEnvironment(object sender, RoutedEventArgs e)
    {
        if (_environment.SignOut())
        {
            MessageBox.Show(
                "Sesión cerrada. La próxima vez que entres en el entorno común de datos se " +
                "te pedirá acceso.",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show(
                "No se pudo cerrar la sesión: hay archivos en uso.\n\n" +
                "Cierra la ventana del entorno común de datos si la tienes abierta y vuelve " +
                "a intentarlo.",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        RefreshSessionState();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var hotkey = HotkeyBox.Text?.Trim() ?? string.Empty;

        // Se valida antes de guardar: un atajo mal escrito dejaría a CMPROYECTOSDESK sin él en
        // silencio hasta que el usuario lo echara de menos.
        if (!_hotkeys.IsValidGesture(hotkey))
        {
            MessageBox.Show(
                $"El atajo «{hotkey}» no es válido.\n\n" +
                "Debe llevar al menos un modificador y una tecla, por ejemplo: Ctrl+Alt+Space.",
                "CMPROYECTOSDESK",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);

            HotkeyBox.Focus();
            HotkeyBox.SelectAll();
            return;
        }

        var wantsStartup = StartWithWindowsBox.IsChecked == true;

        if (wantsStartup != _startup.IsRegistered() && !_startup.SetRegistered(wantsStartup))
        {
            MessageBox.Show(
                "No se pudo cambiar el arranque automático. El resto de ajustes sí se guardarán.",
                "CMPROYECTOSDESK",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        Result = new ApplicationSettings
        {
            Edge = EdgeBox.SelectedIndex == 1 ? PanelEdge.Right : PanelEdge.Left,
            MonitorDeviceName = (MonitorBox.SelectedItem as MonitorChoice)?.DeviceName,
            Mode = (PanelMode)Math.Max(0, ModeBox.SelectedIndex),
            PanelWidth = Math.Round(WidthSlider.Value),
            EdgeActivationEnabled = EdgeActivationBox.IsChecked == true,
            HotZoneWidth = (int)HotZoneSlider.Value,
            ShowDelayMs = (int)ShowDelaySlider.Value,
            HideDelayMs = (int)HideDelaySlider.Value,
            AnimationMs = (int)AnimationSlider.Value,
            ShowLiveThumbnails = LiveThumbnailsBox.IsChecked == true,
            ThumbnailDelayMs = (int)ThumbnailDelaySlider.Value,
            Hotkey = hotkey,
            EnvironmentUrl = CMPROYECTOSDESK.Application.Services.UrlNormalizer.Normalize(
                string.IsNullOrWhiteSpace(EnvironmentUrlBox.Text)
                    ? new ApplicationSettings().EnvironmentUrl
                    : EnvironmentUrlBox.Text),
            EnvironmentProject = (EnvironmentProjectBox.Text ?? string.Empty).Trim().Trim('/'),
            UseCustomColors = UseCustomColorsBox.IsChecked == true,
            HeaderColor = HeaderColorField.ColorHex,
            BodyColor = BodyColorField.ColorHex,
            TextColor = TextColorField.ColorHex,
            AccentColorOverride = AccentColorField.ColorHex,
            PanelOpacityPercent = (int)OpacitySlider.Value,
            StartWithWindows = _startup.IsRegistered(),
            StartupPolicy = (StartupPolicy)Math.Max(0, StartupPolicyBox.SelectedIndex),
            DefaultOpenBehavior = (OpenBehavior)Math.Max(0, OpenBehaviorBox.SelectedIndex),
            GracefulCloseTimeoutSeconds = (int)CloseTimeoutSlider.Value,
            AllowForceClose = AllowForceCloseBox.IsChecked == true,
            AutoSaveMinutes = AutoSaveMinutesOf(AutoSaveBox.SelectedIndex),
            ConvertLinksToSaved = ConvertLinksBox.IsChecked == true,

            // Tocarlo aquí también cuenta como respuesta: no tiene sentido preguntar después
            // por algo que el usuario acaba de decidir.
            ConvertLinksAsked = true,
        };

        DialogResult = true;
        Close();
    }

    /// <summary>
    /// Traducción entre lo que se elige en la lista y los minutos que se guardan.
    ///
    /// Se ofrecen unos pocos intervalos con nombre en vez de un número libre porque aquí un
    /// número libre no aporta nada: esto es una red de seguridad para cuando algo se cuelga,
    /// y afinarla al minuto no protege de nada más. La última opción apaga el reloj y deja
    /// solo el guardado en el momento en que un programa se cierra, que es el importante.
    /// </summary>
    private static int AutoSaveMinutesOf(int index) => index switch
    {
        0 => 10,
        2 => 60,
        3 => 0,
        _ => 30,
    };

    private static int AutoSaveIndexOf(int minutes) => minutes switch
    {
        <= 0 => 3,
        <= 10 => 0,
        <= 30 => 1,
        _ => 2,
    };

    private void OnReset(object sender, RoutedEventArgs e)
    {
        // Restablecer no guarda: rellena los controles con los valores de fábrica y deja
        // que el usuario decida si confirma.
        Load(new ApplicationSettings());
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void OnOpenDataFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = CMPROYECTOSDESKPaths.DataDirectory,
                UseShellExecute = true,
            })?.Dispose();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                $"No se pudo abrir la carpeta:\n{ex.Message}",
                "CMPROYECTOSDESK",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    // Los deslizadores muestran su valor en la propia etiqueta: un deslizador sin número es
    // adivinar, sobre todo con milisegundos.

    private void OnCustomColorsToggled(object sender, RoutedEventArgs e) => UpdateCustomColorsState();

    /// <summary>
    /// Los campos de color se atenúan y se bloquean si no están en uso, en lugar de
    /// desaparecer: así se ve que la opción existe y qué contiene.
    /// </summary>
    private void UpdateCustomColorsState()
    {
        var enabled = UseCustomColorsBox.IsChecked == true;

        CustomColorsPanel.IsEnabled = enabled;
        CustomColorsPanel.Opacity = enabled ? 1.0 : 0.45;
    }

    private void OnOpacityChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(OpacityLabel, "Opacidad del panel", $"{OpacitySlider.Value:0} %");

    private void OnWidthChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(WidthLabel, "Ancho", $"{WidthSlider.Value:0} px");

    private void OnHotZoneChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(HotZoneLabel, "Anchura de la zona sensible", $"{HotZoneSlider.Value:0} px");

    private void OnShowDelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(ShowDelayLabel, "Retardo antes de aparecer", $"{ShowDelaySlider.Value:0} ms");

    private void OnHideDelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(HideDelayLabel, "Retardo antes de ocultarse", $"{HideDelaySlider.Value:0} ms");

    private void OnThumbnailDelayChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(ThumbnailDelayLabel, "Retardo de la vista previa", $"{ThumbnailDelaySlider.Value:0} ms");

    private void OnAnimationChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(AnimationLabel, "Velocidad de la animación", $"{AnimationSlider.Value:0} ms");

    private void OnCloseTimeoutChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SetLabel(CloseTimeoutLabel, "Espera al cerrar", $"{CloseTimeoutSlider.Value:0} s");

    private void UpdateAllLabels()
    {
        SetLabel(WidthLabel, "Ancho", $"{WidthSlider.Value:0} px");
        SetLabel(HotZoneLabel, "Anchura de la zona sensible", $"{HotZoneSlider.Value:0} px");
        SetLabel(ShowDelayLabel, "Retardo antes de aparecer", $"{ShowDelaySlider.Value:0} ms");
        SetLabel(HideDelayLabel, "Retardo antes de ocultarse", $"{HideDelaySlider.Value:0} ms");
        SetLabel(AnimationLabel, "Velocidad de la animación", $"{AnimationSlider.Value:0} ms");
        SetLabel(ThumbnailDelayLabel, "Retardo de la vista previa", $"{ThumbnailDelaySlider.Value:0} ms");
        SetLabel(CloseTimeoutLabel, "Espera al cerrar", $"{CloseTimeoutSlider.Value:0} s");
        SetLabel(OpacityLabel, "Opacidad del panel", $"{OpacitySlider.Value:0} %");
    }

    private static void SetLabel(System.Windows.Controls.TextBlock label, string title, string value)
    {
        if (label is not null)
        {
            label.Text = $"{title}: {value}";
        }
    }

    /// <summary>Una entrada de la lista de monitores.</summary>
    private sealed record MonitorChoice(string? DeviceName, string Label);
}
