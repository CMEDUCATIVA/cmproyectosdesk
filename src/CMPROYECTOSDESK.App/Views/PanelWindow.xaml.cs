using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CMPROYECTOSDESK.Domain;
using Wpf.Ui.Controls;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Ventana del panel lateral. Es deliberadamente pasiva: no decide cuándo aparecer ni
/// dónde colocarse, solo expone lo que el <see cref="Panel.PanelController"/> necesita
/// manipular. Así la lógica de visibilidad se puede leer —y probar— en un único sitio.
/// </summary>
public partial class PanelWindow : Window
{
    public PanelWindow(ViewModels.PanelViewModel treeViewModel)
    {
        InitializeComponent();

        // El árbol tiene su propio modelo de vista; el resto de la ventana no lo necesita,
        // así que se asigna solo al control que lo usa en vez de a toda la ventana.
        TreeExplorer.DataContext = treeViewModel;

        // El pie tambien necesita el modelo: guardar e importar son ordenes suyas. Se le da
        // solo a esa parte, igual que al arbol, para que el resto de la ventana siga sin
        // depender de el.
        FooterActions.DataContext = treeViewModel;
        TreeViewModel = treeViewModel;
    }

    /// <summary>Modelo del árbol, para que el controlador pueda cargarlo al iniciar.</summary>
    public ViewModels.PanelViewModel TreeViewModel { get; }

    /// <summary>El usuario ha pulsado el botón de fijar.</summary>
    public event EventHandler? PinToggled;

    /// <summary>El usuario ha pedido cerrar CMPROYECTOSDESK.</summary>
    public event EventHandler? ExitRequested;

    /// <summary>El usuario ha pedido abrir los ajustes.</summary>
    public event EventHandler? SettingsRequested;

    /// <summary>
    /// El usuario está arrastrando el tirador de ancho. El nuevo ancho no se calcula aquí:
    /// lo resuelve el controlador a partir de la posición real del cursor, que es lo único
    /// fiable mientras la propia ventana se está redimensionando bajo el ratón.
    /// </summary>
    public event EventHandler? ResizeDragging;

    /// <summary>El usuario ha soltado el tirador: es el momento de guardar el ancho.</summary>
    public event EventHandler? ResizeCompleted;

    /// <summary>
    /// Coloca el tirador en el borde interior del panel: a la derecha si está acoplado a la
    /// izquierda, y al revés.
    /// </summary>
    public void SetResizeGripEdge(PanelEdge edge)
    {
        // El tipo va cualificado: la propia ventana tiene una propiedad HorizontalAlignment
        // que oculta el nombre del enumerado.
        ResizeGrip.HorizontalAlignment = edge == PanelEdge.Left
            ? System.Windows.HorizontalAlignment.Right
            : System.Windows.HorizontalAlignment.Left;
    }

    /// <summary>Desplazamiento horizontal actual del contenido.</summary>
    public double CurrentSlideOffset => SlideTransform.X;

    /// <summary>
    /// Desliza el contenido horizontalmente. Con duración cero se coloca de golpe, que es
    /// lo que corresponde cuando el usuario tiene las animaciones desactivadas en Windows.
    /// </summary>
    public void AnimateSlide(double from, double to, TimeSpan duration, Action? onCompleted = null)
    {
        if (duration <= TimeSpan.Zero)
        {
            SlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            SlideTransform.X = to;
            onCompleted?.Invoke();
            return;
        }

        var animation = new DoubleAnimation(from, to, new Duration(duration))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };

        if (onCompleted is not null)
        {
            animation.Completed += (_, _) => onCompleted();
        }

        SlideTransform.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    /// <summary>Coloca el contenido en su posición final sin animar.</summary>
    public void SetSlideOffset(double offset)
    {
        SlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
        SlideTransform.X = offset;
    }

    public void SetPinned(bool pinned)
    {
        PinIcon.Symbol = pinned ? SymbolRegular.PinOff24 : SymbolRegular.Pin24;
        PinButton.ToolTip = pinned
            ? "Dejar de fijar el panel"
            : "Fijar el panel para que no se oculte";
    }

    /// <summary>
    /// Detalle técnico —tema activo, monitor y escala— en la información emergente del
    /// título. Antes ocupaba una línea propia bajo el nombre; ahí solo servía para recargar
    /// la cabecera, porque es un dato de diagnóstico, no algo que haga falta leer a diario.
    /// </summary>
    public void SetDiagnostics(string diagnostics) => BrandText.ToolTip = diagnostics;

    private void OnResizeGripDragDelta(
        object sender, System.Windows.Controls.Primitives.DragDeltaEventArgs e) =>
        ResizeDragging?.Invoke(this, EventArgs.Empty);

    private void OnResizeGripDragCompleted(
        object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e) =>
        ResizeCompleted?.Invoke(this, EventArgs.Empty);

    private void OnPinClicked(object sender, RoutedEventArgs e) =>
        PinToggled?.Invoke(this, EventArgs.Empty);

    private void OnExitClicked(object sender, RoutedEventArgs e) =>
        ExitRequested?.Invoke(this, EventArgs.Empty);

    private void OnSettingsClicked(object sender, RoutedEventArgs e) =>
        SettingsRequested?.Invoke(this, EventArgs.Empty);
}
