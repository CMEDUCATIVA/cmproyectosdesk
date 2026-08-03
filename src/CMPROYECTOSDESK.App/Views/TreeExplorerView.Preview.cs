using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using CMPROYECTOSDESK.App.Panel;
using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// La vista previa en vivo al pasar el ratón por una fila (§16).
///
/// Aquí solo se decide **sobre qué fila está el ratón** y dónde cae esa fila en la pantalla;
/// el resto —el retardo, la ventanita, la miniatura— vive en <see cref="ThumbnailBubbles"/>.
/// La regla que manda es la del usuario: si la fila no tiene ventana viva, no se enseña nada.
/// </summary>
public partial class TreeExplorerView
{
    private ThumbnailBubbles? _bubbles;
    private NodeViewModel? _hovered;

    /// <summary>
    /// Le da a la vista quien sabe enseñar vistas previas. Se hace así, y no por el
    /// constructor, porque este control lo crea el XAML de la ventana del panel y ahí no hay
    /// inyección de dependencias que valga.
    /// </summary>
    public void UseThumbnails(ThumbnailBubbles bubbles) => _bubbles = bubbles;

    private void OnTreeMouseMoveForPreview(object sender, MouseEventArgs e)
    {
        TrackActiveTree(sender);

        if (_bubbles is null || _draggedNode is not null)
        {
            return;
        }

        var node = FindItemAt(e.GetPosition(ActiveTree))?.DataContext as NodeViewModel;

        if (node is null || LiveWindowOf(node) is not { } window)
        {
            _hovered = null;
            _bubbles.Cancel();
            return;
        }

        if (ReferenceEquals(node, _hovered))
        {
            return;
        }

        _hovered = node;

        if (FindItemAt(e.GetPosition(ActiveTree)) is not { } item)
        {
            return;
        }

        _bubbles.Schedule(
            window,
            node.DisplayName,
            RowOnScreen(item),
            PanelOnScreen());
    }

    private void OnTreeMouseLeaveForPreview(object sender, MouseEventArgs e)
    {
        _hovered = null;
        _bubbles?.Cancel();
    }

    /// <summary>
    /// Lo mismo, sobre la lista de resultados de la búsqueda.
    ///
    /// Va aparte porque los resultados no son filas del árbol: cada uno envuelve a su nodo y
    /// se dibujan en otra lista. Lo que se enseña, en cambio, es exactamente lo mismo, y no
    /// tendría ningún sentido que buscar una ventana te dejara sin ver cuál es.
    /// </summary>
    private void OnSearchMouseMoveForPreview(object sender, MouseEventArgs e)
    {
        if (_bubbles is null)
        {
            return;
        }

        var item = FindAncestor<ListBoxItem>(
            e.OriginalSource as DependencyObject ?? SearchList);

        if (item?.DataContext is not SearchResultViewModel result
            || LiveWindowOf(result.Node) is not { } window)
        {
            _hovered = null;
            _bubbles.Cancel();
            return;
        }

        if (ReferenceEquals(result.Node, _hovered))
        {
            return;
        }

        _hovered = result.Node;

        _bubbles.Schedule(
            window,
            result.DisplayName,
            RowOnScreen(item),
            PanelOnScreen());
    }

    /// <summary>
    /// La ventana viva de una fila, si la tiene. Es la única condición para enseñar algo:
    /// una rama, una fila cerrada o una rota no tienen nada que enseñar.
    /// </summary>
    private static nint? LiveWindowOf(NodeViewModel node)
    {
        if (!node.IsResource || !node.IsOpen)
        {
            return null;
        }

        return node.Resource?.LastKnownWindowHandle is { } handle && handle != 0
            ? (nint)handle
            : null;
    }

    /// <summary>
    /// Rectángulo de la fila en píxeles reales de pantalla.
    ///
    /// El alto se pide aparte porque una fila del árbol desplegada mide lo que mide toda su
    /// rama; en la lista de búsqueda, en cambio, cada elemento mide lo suyo.
    /// </summary>
    private WindowRect RowOnScreen(FrameworkElement item)
    {
        var top = item.PointToScreen(new Point(0, 0));
        var height = item is TreeViewItem row ? GetHeaderHeight(row) : item.ActualHeight;
        var scale = VisualTreeHelper.GetDpi(this);

        return new WindowRect(
            (int)top.X,
            (int)top.Y,
            (int)(top.X + (item.ActualWidth * scale.DpiScaleX)),
            (int)(top.Y + (height * scale.DpiScaleY)));
    }

    /// <summary>Rectángulo del panel entero, para saber por qué lado sale la burbuja.</summary>
    private WindowRect PanelOnScreen()
    {
        var window = Window.GetWindow(this)!;

        var topLeft = window.PointToScreen(new Point(0, 0));
        var bottomRight = window.PointToScreen(new Point(window.ActualWidth, window.ActualHeight));

        return new WindowRect(
            (int)topLeft.X, (int)topLeft.Y, (int)bottomRight.X, (int)bottomRight.Y);
    }
}
