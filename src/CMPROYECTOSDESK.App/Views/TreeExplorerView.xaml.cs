using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.App.Views.DragDrop;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Árbol jerárquico del panel (§5, §8, §9).
///
/// El arrastrar y soltar está aquí, en código, y no en un comportamiento declarativo: hace
/// falta pruebas de impacto sobre el árbol visual, adornos y temporizadores, y repartir eso
/// entre XAML y varias clases lo haría más difícil de seguir, no más limpio. La decisión de
/// si un movimiento es válido, en cambio, no se toma aquí: se delega en el mismo cálculo
/// que después ejecuta el movimiento, para que lo que se ve al arrastrar y lo que ocurre al
/// soltar no puedan discrepar.
/// </summary>
public partial class TreeExplorerView : UserControl
{
    /// <summary>Tiempo que hay que mantenerse sobre una rama cerrada para que se abra sola (§8).</summary>
    private static readonly TimeSpan AutoExpandDelay = TimeSpan.FromMilliseconds(700);

    /// <summary>Franja superior e inferior de la fila que significa «insertar como hermano».</summary>
    private const double EdgeZoneRatio = 0.30;

    private const string DragFormat = "CMPROYECTOSDESK.Node";

    private readonly DispatcherTimer _autoExpandTimer;
    private readonly DispatcherTimer _clickActionTimer;

    private Point _mouseDownPoint;
    private NodeViewModel? _pendingDragNode;
    private NodeViewModel? _pendingClickNode;
    private NodeViewModel? _draggedNode;
    private InsertionAdorner? _adorner;
    private TreeViewItem? _adornedItem;
    private NodeViewModel? _autoExpandCandidate;

    public TreeExplorerView()
    {
        InitializeComponent();

        _autoExpandTimer = new DispatcherTimer { Interval = AutoExpandDelay };
        _autoExpandTimer.Tick += OnAutoExpandTick;

        // Un clic actúa sobre el recurso y dos lo renombran, así que el clic simple no
        // puede actuar de inmediato: hay que esperar a saber si viene un segundo. Se usa el
        // umbral de doble clic que el usuario tenga configurado en Windows, ni más ni
        // menos, para que el gesto responda igual que en el resto del sistema.
        _clickActionTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(System.Windows.Forms.SystemInformation.DoubleClickTime),
        };

        _clickActionTimer.Tick += OnClickActionTick;
    }

    private PanelViewModel? ViewModel => DataContext as PanelViewModel;

    /// <summary>
    /// El arbol sobre el que esta ocurriendo el gesto.
    ///
    /// Hay dos: el principal y el del kanban, anclado abajo. Comparten manejadores porque
    /// comparten comportamiento —arrastrar, soltar, pulsar— y lo unico que cambia es sobre
    /// cual se calculan las posiciones. Se apunta al recibir el evento y no se adivina.
    /// </summary>
    private System.Windows.Controls.TreeView ActiveTree => _activeTree ?? Tree;

    private System.Windows.Controls.TreeView? _activeTree;

    /// <summary>Anota que el gesto viene de ese arbol. Lo llaman los manejadores compartidos.</summary>
    private void TrackActiveTree(object sender)
    {
        if (sender is System.Windows.Controls.TreeView tree)
        {
            _activeTree = tree;
        }
    }


    // ------------------------------------------------------------------ Auxiliares

    /// <summary>
    /// El botón derecho selecciona la fila antes de abrir el menú.
    ///
    /// El menú contextual cuelga del árbol entero y actúa sobre la fila seleccionada, así que
    /// sin esto pulsaba sobre la que estuviera elegida de antes: había que hacer un clic
    /// izquierdo primero para que el menú hablara de la fila que se quería. Nadie hace eso;
    /// se pulsa con el derecho directamente sobre lo que se quiere tocar.
    ///
    /// Y de paso se cancela la acción pendiente del clic izquierdo: si alguien pulsa
    /// izquierdo y derecho seguidos, lo último que quiere es que además se le abra algo.
    /// </summary>
    private void OnTreePreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        CancelPendingClick();

        TrackActiveTree(sender);

        if (FindItemAt(e.GetPosition(ActiveTree)) is { } item && !item.IsSelected)
        {
            item.IsSelected = true;
        }
    }

    /// <summary>Fila que hay bajo un punto del árbol, o <c>null</c> si es zona vacía.</summary>
    private TreeViewItem? FindItemAt(Point point)
    {
        var result = VisualTreeHelper.HitTest(ActiveTree, point);
        return result?.VisualHit is null ? null : FindAncestor<TreeViewItem>(result.VisualHit);
    }

    /// <summary>
    /// Alto de la fila sin contar su descendencia. Un elemento desplegado mide lo que mide
    /// toda su rama, así que se descuenta el contenedor de los hijos.
    /// </summary>
    private static double GetHeaderHeight(TreeViewItem item)
    {
        var childrenHost = FindDescendant<ItemsPresenter>(item);
        var childrenHeight = childrenHost?.ActualHeight ?? 0;

        var header = item.ActualHeight - childrenHeight;
        return header > 1 ? header : item.ActualHeight;
    }

    private double GetItemTop(TreeViewItem item) =>
        item.TranslatePoint(new Point(0, 0), ActiveTree).Y;

    private static T? FindAncestor<T>(DependencyObject? start) where T : DependencyObject
    {
        for (var current = start; current is not null; current = ParentOf(current))
        {
            if (current is T match)
            {
                return match;
            }
        }

        return null;
    }

    /// <summary>
    /// El padre de un elemento, sea visual o lógico.
    ///
    /// Hacen falta las dos vías: lo que sale de una plantilla vive en el árbol visual, y hay
    /// piezas —menús contextuales, elementos emergentes— que solo están en el lógico.
    /// </summary>
    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual or System.Windows.Media.Media3D.Visual3D
            ? VisualTreeHelper.GetParent(node)
            : LogicalTreeHelper.GetParent(node);

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        var count = VisualTreeHelper.GetChildrenCount(parent);

        for (var i = 0; i < count; i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);

            if (child is T match)
            {
                return match;
            }

            // No se entra en las filas hijas: buscamos el contenedor de esta fila, no el
            // de sus descendientes.
            if (child is TreeViewItem)
            {
                continue;
            }

            if (FindDescendant<T>(child) is { } nested)
            {
                return nested;
            }
        }

        return null;
    }
}
