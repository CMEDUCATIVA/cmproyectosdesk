using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Marco que resalta la ventana señalada mientras se elige cuál vincular.
///
/// Es una lámina: se ve por encima de todo, no recibe clics y no roba el foco. Si los
/// recibiera, pulsar para elegir sería pulsar sobre el marco y la ventana de debajo nunca
/// llegaría a señalarse.
///
/// La posición se fija en píxeles físicos con <see cref="IPanelWindowEffects.PlaceWindow"/>
/// y no con las propiedades de WPF. Es a propósito: WPF trabaja en unidades independientes
/// del dispositivo, y con dos monitores a escalas distintas el marco aparecería desplazado
/// respecto a la ventana que pretende señalar.
/// </summary>
public partial class WindowHighlightWindow : Window
{
    /// <summary>
    /// Holgura alrededor de la ventana señalada, en píxeles físicos. Tiene que coincidir
    /// con el margen del contenido para que el halo quepa entero.
    /// </summary>
    private const int Bleed = 14;

    private readonly IPanelWindowEffects _effects;
    private nint _handle;

    public WindowHighlightWindow(IPanelWindowEffects effects)
    {
        _effects = effects;

        InitializeComponent();

        SourceInitialized += (_, _) =>
        {
            _handle = new WindowInteropHelper(this).Handle;
            _effects.ApplyClickThrough(_handle);
        };
    }

    /// <summary>Color del marco y del halo. Sigue al color de énfasis del panel.</summary>
    public void SetAccent(Color color)
    {
        if (Resources["Highlight"] is SolidColorBrush brush)
        {
            brush.Color = color;
        }

        Glow.Color = color;
    }

    /// <summary>
    /// Mueve el marco a la ventana señalada. Con <c>null</c> se aparta de la vista, que es
    /// lo que ocurre cuando bajo el cursor no hay ninguna ventana válida.
    /// </summary>
    public void Track(WindowReference? target)
    {
        if (target is null || target.Bounds.Width <= 0 || target.Bounds.Height <= 0)
        {
            Fade(0);
            return;
        }

        TitleText.Text = target.Title;

        AppText.Text = target.IsElevated
            ? $"{target.ProcessName}  ·  se ejecuta como administrador"
            : target.ProcessName;

        var bounds = target.Bounds;

        _effects.PlaceWindow(
            _handle,
            new WindowRect(
                bounds.Left - Bleed,
                bounds.Top - Bleed,
                bounds.Right + Bleed,
                bounds.Bottom + Bleed),
            topMost: true);

        Fade(1);
    }

    /// <summary>
    /// Aparecer y desaparecer con un fundido corto. Saltar de ventana en ventana con el
    /// marco apareciendo de golpe se lee como parpadeo; con el fundido se sigue con la
    /// vista sin esfuerzo.
    /// </summary>
    private void Fade(double to)
    {
        if (Math.Abs(Opacity - to) < 0.01)
        {
            return;
        }

        BeginAnimation(OpacityProperty, new DoubleAnimation
        {
            To = to,
            Duration = TimeSpan.FromMilliseconds(90),
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut },
        });
    }
}
