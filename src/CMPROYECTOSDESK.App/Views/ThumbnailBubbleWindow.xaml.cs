using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using CMPROYECTOSDESK.Application.Abstractions;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// La burbuja de vista previa: una ventanita pegada al panel que enseña, en vivo, lo que hay
/// dentro de la ventana de una fila (§16).
///
/// Es una ventana aparte y no un cuadro dentro del panel porque no queda otra: el compositor
/// dibuja la miniatura **encima** del contenido de la ventana de destino, así que si viviera
/// dentro del panel taparía el árbol. Aquí, en cambio, ese comportamiento juega a favor: el
/// marco y los textos se dibujan alrededor del hueco y la imagen ocupa exactamente el hueco.
///
/// No se activa al mostrarse —<c>ShowActivated=False</c>— porque robar el foco al pasar el
/// ratón sería intolerable: interrumpiría lo que el usuario está escribiendo.
/// </summary>
public partial class ThumbnailBubbleWindow : Window
{
    private readonly IWindowThumbnails _thumbnails;
    private IWindowThumbnail? _thumbnail;

    /// <summary>Ventana que se está enseñando, para poder traerla al frente al pulsar.</summary>
    public nint SourceWindow { get; private set; }

    /// <summary>Alguien ha pulsado la burbuja: quien escuche trae la ventana al frente.</summary>
    public event EventHandler? Activated;

    public ThumbnailBubbleWindow(IWindowThumbnails thumbnails)
    {
        _thumbnails = thumbnails;

        InitializeComponent();

        MouseLeftButtonUp += (_, _) => Activated?.Invoke(this, EventArgs.Empty);
        Cursor = Cursors.Hand;
    }

    /// <summary>
    /// Engancha la miniatura de esa ventana y devuelve el alto que necesita la burbuja para
    /// respetar la proporción del original, o <c>null</c> si no hay miniatura posible.
    /// </summary>
    public double? Prepare(nint source, string title, double width)
    {
        Detach();

        var handle = new WindowInteropHelper(this).EnsureHandle();
        var thumbnail = _thumbnails.Attach(handle, source);

        if (thumbnail is null || thumbnail.SourceSize.IsEmpty)
        {
            thumbnail?.Dispose();
            return null;
        }

        _thumbnail = thumbnail;
        SourceWindow = source;

        TitleText.Text = title;

        // El hueco de la imagen conserva la proporción de la ventana original, con un tope:
        // una ventana muy alta —o un monitor vertical— daría una burbuja del alto de la
        // pantalla.
        var interior = width - (2 * FrameThickness);
        var ratio = (double)thumbnail.SourceSize.Height / thumbnail.SourceSize.Width;
        var imageHeight = Math.Clamp(interior * ratio, MinimumImageHeight, MaximumImageHeight);

        Width = width;
        Height = imageHeight + ChromeHeight;

        return Height;
    }

    /// <summary>
    /// Coloca la miniatura dentro del hueco reservado. Se llama cuando la ventana ya está
    /// visible y medida: antes, el hueco todavía no tiene tamaño real.
    /// </summary>
    public void PlaceThumbnail()
    {
        if (_thumbnail is null)
        {
            return;
        }

        var origin = ThumbnailArea.TranslatePoint(new Point(0, 0), this);
        var scale = VisualTreeHelper.GetDpi(this);

        // El compositor trabaja en píxeles reales y WPF en unidades independientes del
        // dispositivo. Sin esta conversión, la miniatura se sale del hueco en cuanto la
        // pantalla no está al 100 %.
        int ToPixels(double value, double factor) => (int)Math.Round(value * factor);

        _thumbnail.Place(
            ToPixels(origin.X + 1, scale.DpiScaleX),
            ToPixels(origin.Y + 1, scale.DpiScaleY),
            ToPixels(origin.X + ThumbnailArea.ActualWidth - 1, scale.DpiScaleX),
            ToPixels(origin.Y + ThumbnailArea.ActualHeight - 1, scale.DpiScaleY));
    }

    /// <summary>Suelta la miniatura. Sin esto, el compositor seguiría dibujando una ventana
    /// que ya no viene al caso dentro de una burbuja escondida.</summary>
    public void Detach()
    {
        _thumbnail?.Dispose();
        _thumbnail = null;
        SourceWindow = 0;
    }

    /// <summary>Borde y relleno del marco, a cada lado.</summary>
    private const double FrameThickness = 11;

    /// <summary>Lo que ocupa todo lo que no es la imagen: el marco y el título.</summary>
    private const double ChromeHeight = 46;

    private const double MinimumImageHeight = 90;

    private const double MaximumImageHeight = 300;
}
