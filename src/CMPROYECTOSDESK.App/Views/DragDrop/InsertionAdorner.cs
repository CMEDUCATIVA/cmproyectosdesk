using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace CMPROYECTOSDESK.App.Views.DragDrop;

/// <summary>
/// Dibuja el indicador de destino mientras se arrastra (§8): una línea de inserción entre
/// dos elementos, o un recuadro alrededor de la rama que va a recibir el nodo.
///
/// Se pinta sobre la capa de adornos y no dentro del árbol para no alterar la disposición
/// de las filas: un indicador que empujara el contenido haría que el destino se moviera
/// justo cuando el usuario apunta a él.
/// </summary>
public sealed class InsertionAdorner : Adorner
{
    private const double LineThickness = 2.0;
    private const double MarkerRadius = 3.0;

    private readonly Pen _pen;
    private readonly Brush _fill;

    public InsertionAdorner(UIElement adornedElement, Brush accent, bool isValid)
        : base(adornedElement)
    {
        IsHitTestVisible = false;

        var color = isValid ? accent : new SolidColorBrush(Color.FromRgb(0xC4, 0x2B, 0x1C));
        color.Freeze();

        _fill = color;
        _pen = new Pen(color, LineThickness);
        _pen.Freeze();
    }

    /// <summary>Posición relativa al elemento adornado.</summary>
    public DropPosition Position { get; set; } = DropPosition.Into;

    /// <summary>Sangría izquierda de la línea, para que coincida con el nivel de destino.</summary>
    public double Indent { get; set; }

    /// <summary>
    /// Alto de la fila propiamente dicha. Un <c>TreeViewItem</c> desplegado mide lo que
    /// mide toda su descendencia, así que sin este dato la línea de inserción se dibujaría
    /// al final de la rama entera en vez de justo debajo del elemento apuntado.
    /// </summary>
    public double HeaderHeight { get; set; }

    protected override void OnRender(DrawingContext drawingContext)
    {
        var size = AdornedElement.RenderSize;
        var height = HeaderHeight > 0 ? Math.Min(HeaderHeight, size.Height) : size.Height;

        if (Position == DropPosition.Into)
        {
            // Recuadro redondeado: indica que el elemento entrará dentro de esta rama.
            var rect = new Rect(1, 1, Math.Max(0, size.Width - 2), Math.Max(0, height - 2));
            drawingContext.DrawRoundedRectangle(null, _pen, rect, 4, 4);
            return;
        }

        var y = Position == DropPosition.Before ? LineThickness / 2 : height - (LineThickness / 2);
        var start = new Point(Indent, y);
        var end = new Point(size.Width, y);

        drawingContext.DrawLine(_pen, start, end);

        // Un punto en el extremo izquierdo deja claro a qué nivel de sangría entra.
        drawingContext.DrawEllipse(_fill, null, start, MarkerRadius, MarkerRadius);
    }
}
