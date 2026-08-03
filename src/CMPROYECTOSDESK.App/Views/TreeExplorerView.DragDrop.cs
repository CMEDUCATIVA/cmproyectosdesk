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
/// Arrastrar y soltar (§8), y el clic que abre: comparten el mismo gesto de raton, asi que
/// comparten archivo. Aqui se decide si lo que empezo como una pulsacion acaba siendo un
/// arrastre, un clic simple o un doble clic.
/// </summary>
public partial class TreeExplorerView
{
    // --------------------------------------------------------- Arrastrar y soltar (§8)

    private void OnTreePreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        TrackActiveTree(sender);
        _mouseDownPoint = e.GetPosition(ActiveTree);
        _pendingDragNode = null;

        // Pulsar sobre la caja de edición o sobre el desplegable no debe iniciar un arrastre.
        if (FindAncestor<TextBox>((DependencyObject)e.OriginalSource) is not null
            || FindAncestor<ToggleButton>((DependencyObject)e.OriginalSource) is not null)
        {
            return;
        }

        // Un clic nuevo cancela la acción pendiente del anterior.
        CancelPendingClick();

        _pendingDragNode = FindItemAt(e.GetPosition(ActiveTree))?.DataContext as NodeViewModel;

        // La fila se marca ya, al bajar el botón, sin esperar a nada. Es el acuse de recibo
        // del clic: sin él, el medio segundo que la acción tiene que esperar es silencio, y
        // quien pulsa cree que no ha entrado y vuelve a pulsar.
        if (_pendingDragNode is { IsBusy: false } node
            && IsActionArea((DependencyObject)e.OriginalSource, node))
        {
            node.IsPressed = true;
        }
    }

    /// <summary>
    /// La zona de la fila que actúa: el nombre, el distintivo de estado y —solo en las
    /// ramas— su carpeta.
    ///
    /// El distintivo cuenta porque es lo que se mira antes de decidir. Ver «Cerrado» y
    /// pulsarlo esperando que abra es el gesto natural; que no pasara nada se lee como que el
    /// panel no responde, no como que hay que pulsar dos centímetros más a la izquierda.
    ///
    /// La carpeta de una rama cuenta por lo mismo: es el dibujo de una carpeta, y una carpeta
    /// se abre pulsándola. Desde que se quitó el desplegable, además, es lo único que queda a
    /// la izquierda del nombre. En un recurso, en cambio, el icono no actúa: pulsar el icono
    /// de un Word no significa nada en particular, y dejarlo fuera reduce las aperturas por
    /// descuido.
    /// </summary>
    private static bool IsActionArea(DependencyObject source, NodeViewModel node) =>
        IsInside(source, "NameText")
        || IsInside(source, "StateChip")
        || (node.IsBranch && IsInside(source, "RowIcon"));

    /// <summary>
    /// Si lo pulsado está dentro del elemento con ese nombre, sea cual sea su tipo.
    ///
    /// Se busca por nombre y no por tipo, y es la corrección de un fallo medido: buscar «el
    /// Grid más cercano» encontraba un Grid de dentro del propio icono —los controles traen
    /// su plantilla, con sus contenedores— y nunca llegaba al de la fila. Pulsar la carpeta
    /// de una rama no hacía nada. El nombre sí es nuestro y no lo pone ninguna librería.
    /// </summary>
    private static bool IsInside(DependencyObject? start, string name)
    {
        for (var current = start; current is not null; current = ParentOf(current))
        {
            if (current is FrameworkElement element
                && string.Equals(element.Name, name, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Solo el texto del nombre. Es lo que puede empezar un renombrado: el doble clic sobre
    /// el icono, sobre el distintivo o sobre el hueco de la fila no abre la caja de edición,
    /// porque nadie va al icono a cambiar un nombre y sí acaba dando dos clics ahí por prisa.
    /// </summary>
    private static bool IsNameArea(DependencyObject source) => IsInside(source, "NameText");

    /// <summary>
    /// Un clic sobre el nombre actúa sobre el recurso —lo trae al frente, y al siguiente
    /// clic lo minimiza (§11)—; dos clics lo renombran (§7). En una rama, despliega.
    ///
    /// La acción del clic simple no puede ejecutarse al instante: si lo hiciera, el primer
    /// clic de un doble clic ya habría minimizado la ventana antes de que llegara el
    /// segundo. Por eso se espera al umbral de doble clic de Windows y, si llega el segundo,
    /// se descarta la acción y se renombra.
    ///
    /// Es el precio de tener las dos cosas en el mismo gesto: dos clics seguidos son un
    /// doble clic para Windows, y no hay forma de distinguirlos sin esperar. Quien prefiera
    /// respuesta instantánea tiene F2 y el menú contextual para renombrar.
    /// </summary>
    private void OnTreePreviewMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        var node = _pendingDragNode;
        _pendingDragNode = null;

        if (node is null || node.IsEditing || _draggedNode is not null)
        {
            return;
        }

        // Solo cuenta el clic sobre el nombre, sobre el distintivo de estado o sobre la
        // carpeta de una rama. Sobre los botones de la fila no debe pasar nada.
        if (!IsActionArea((DependencyObject)e.OriginalSource, node))
        {
            return;
        }

        // La carpeta de una rama responde **al instante**, sin la espera del doble clic.
        //
        // Esa espera existe solo donde hay ambigüedad: sobre el nombre, dos clics renombran,
        // así que el primero tiene que esperar a saber si viene un segundo. Sobre el icono no
        // hay segundo gesto —el doble clic ahí ya no hace nada—, y esperar medio segundo se
        // sentía como que la carpeta no obedecía: quien pulsa vuelve a pulsar, el segundo
        // clic cancela la acción del primero y la vuelve a programar, y acaba pareciendo que
        // hacen falta dos clics para desplegar una carpeta.
        if (node.IsBranch && IsInside((DependencyObject)e.OriginalSource, "RowIcon"))
        {
            ActOn(node);
            return;
        }

        _pendingClickNode = node;
        _clickActionTimer.Start();
    }

    private void OnClickActionTick(object? sender, EventArgs e)
    {
        _clickActionTimer.Stop();

        var node = _pendingClickNode;
        _pendingClickNode = null;

        if (node is not null && !node.IsEditing)
        {
            ActOn(node);
        }
    }

    /// <summary>
    /// Descarta la acción que estaba esperando su turno y quita la marca de apretado. Se
    /// llama cuando el gesto acaba siendo otra cosa: un arrastre, un renombrado o un clic
    /// nuevo en otro sitio.
    /// </summary>
    private void CancelPendingClick()
    {
        _clickActionTimer.Stop();

        if (_pendingClickNode is { } pending)
        {
            pending.IsPressed = false;
        }

        if (_pendingDragNode is { } dragging)
        {
            dragging.IsPressed = false;
        }

        _pendingClickNode = null;
    }

    private void ActOn(NodeViewModel node)
    {
        // El nombre es el botón: abre si está cerrado, trae al frente si está minimizado y
        // minimiza si está a la vista. La marca de apretado la suelta el propio comando
        // cuando la operación termina, no aquí: es lo que mantiene la señal encendida
        // mientras el programa arranca.
        if (node.IsResource && ViewModel is { } resourceVm)
        {
            resourceVm.ToggleResourceCommand.Execute(node);
            return;
        }

        // En lo que no es un recurso, la acción es inmediata y la marca sobra.
        node.IsPressed = false;

        // El entorno común es la cabecera de su sección: al pulsarlo despliega los módulos
        // y no abre nada. Quien lleva a algún sitio es cada módulo, con su propia dirección.
        // La primera vez, sin embargo, lleva al acceso: hay que iniciar sesión y elegir
        // proyecto antes de que haya módulos que desplegar.
        if (node.IsEnvironmentRoot)
        {
            ViewModel?.ActivateEnvironmentCommand.Execute(node);
            return;
        }

        // En una rama no hay nada que abrir: lo equivalente es desplegarla o contraerla.
        if (node.IsBranch && node.HasChildren)
        {
            node.IsExpanded = !node.IsExpanded;
        }
    }

    private void OnTreePreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || _pendingDragNode is null || _draggedNode is not null)
        {
            return;
        }

        var current = e.GetPosition(ActiveTree);
        var delta = current - _mouseDownPoint;

        // El umbral del sistema evita que un clic con un temblor de mano se interprete
        // como arrastre.
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance)
        {
            return;
        }

        _draggedNode = _pendingDragNode;
        _pendingDragNode = null;

        // Si el gesto acaba siendo un arrastre, no era ni una acción ni un renombrado.
        CancelPendingClick();

        try
        {
            var data = new DataObject(DragFormat, _draggedNode.Id);
            System.Windows.DragDrop.DoDragDrop(ActiveTree, data, DragDropEffects.Move);
        }
        finally
        {
            // DoDragDrop es síncrono: al volver, el arrastre ha terminado de una forma u
            // otra y hay que dejar la vista limpia pase lo que pase.
            EndDrag();
        }
    }

    private void OnTreeDragOver(object sender, DragEventArgs e)
    {
        // Sin esto, al pasar el ratón sobre el kanban las posiciones se seguían midiendo
        // contra el árbol de arriba: el punto caía donde no era, no se encontraba ninguna
        // fila debajo y el destino salía siempre inválido. Era justo lo que impedía soltar
        // nada dentro del tablero.
        TrackActiveTree(sender);

        e.Handled = true;
        e.Effects = DragDropEffects.None;

        if (ViewModel is not { } vm)
        {
            return;
        }

        // Arrastre desde fuera: archivos del Explorador o direcciones de un navegador (§6, §14).
        if (_draggedNode is null)
        {
            if (DragDataReader.HasDroppableContent(e.Data))
            {
                var externalTarget = FindItemAt(e.GetPosition(ActiveTree))?.DataContext as NodeViewModel;
                HighlightExternalTarget(externalTarget);
                e.Effects = DragDropEffects.Copy;
            }

            return;
        }

        var position = e.GetPosition(ActiveTree);
        var targetItem = FindItemAt(position);
        var targetNode = targetItem?.DataContext as NodeViewModel;

        ClearDropHighlight();

        if (targetItem is null || targetNode is null)
        {
            // Zona vacía bajo el árbol: el elemento pasa a ser una rama raíz al final.
            RemoveAdorner();
            StopAutoExpand();

            var rootPlan = vm.PlanMove(_draggedNode.Id, null, int.MaxValue);
            e.Effects = rootPlan.IsValid ? DragDropEffects.Move : DragDropEffects.None;
            return;
        }

        var drop = ResolveDropPosition(targetItem, position, targetNode);
        var (parentId, insertIndex) = ResolveTarget(vm, targetNode, drop);
        var plan = vm.PlanMove(_draggedNode.Id, parentId, insertIndex);

        ShowAdorner(targetItem, drop, plan.IsValid);

        if (drop == DropPosition.Into)
        {
            targetNode.IsDropTarget = plan.IsValid;
            targetNode.IsInvalidDropTarget = !plan.IsValid;
        }

        UpdateAutoExpand(targetNode, drop, plan.IsValid);

        e.Effects = plan.IsValid ? DragDropEffects.Move : DragDropEffects.None;
    }

    private void OnTreeDragLeave(object sender, DragEventArgs e)
    {
        RemoveAdorner();
        ClearDropHighlight();
        StopAutoExpand();
    }

    private async void OnTreeDrop(object sender, DragEventArgs e)
    {
        // El árbol donde se suelta puede no ser el mismo donde empezó el arrastre: se puede
        // traer algo de arriba hasta una columna del kanban, que es el gesto central del
        // tablero.
        TrackActiveTree(sender);

        e.Handled = true;

        var dragged = _draggedNode;
        RemoveAdorner();
        ClearDropHighlight();
        StopAutoExpand();

        if (ViewModel is not { } vm)
        {
            return;
        }

        // Contenido soltado desde fuera: se da de alta como recurso nuevo (§6, §14).
        if (dragged is null)
        {
            var dropTarget = FindItemAt(e.GetPosition(ActiveTree))?.DataContext as NodeViewModel;

            var paths = DragDataReader.ReadPaths(e.Data);
            if (paths.Count > 0)
            {
                await vm.AddDroppedPathsAsync(paths, dropTarget);
                return;
            }

            if (DragDataReader.ReadUrl(e.Data) is { } url)
            {
                await vm.AddDroppedUrlAsync(url.Url, url.Title, dropTarget);
            }

            return;
        }

        var position = e.GetPosition(ActiveTree);
        var targetItem = FindItemAt(position);
        var targetNode = targetItem?.DataContext as NodeViewModel;

        Guid? parentId;
        int insertIndex;

        if (targetItem is null || targetNode is null)
        {
            parentId = null;
            insertIndex = int.MaxValue;
        }
        else
        {
            var drop = ResolveDropPosition(targetItem, position, targetNode);
            (parentId, insertIndex) = ResolveTarget(vm, targetNode, drop);
        }

        await vm.MoveAsync(dragged.Id, parentId, insertIndex);
    }

    /// <summary>
    /// Decide si el cursor está pidiendo insertar antes, después o dentro. Las franjas
    /// superior e inferior de la fila insertan como hermano; el centro entra en la rama.
    /// En una hoja no existe «dentro»: la fila se parte por la mitad.
    /// </summary>
    private DropPosition ResolveDropPosition(TreeViewItem item, Point positionInTree, NodeViewModel node)
    {
        var relative = positionInTree.Y - GetItemTop(item);
        var height = GetHeaderHeight(item);

        if (height <= 0)
        {
            return DropPosition.Into;
        }

        var ratio = Math.Clamp(relative / height, 0, 1);

        if (!node.IsBranch)
        {
            return ratio < 0.5 ? DropPosition.Before : DropPosition.After;
        }

        return ratio switch
        {
            < EdgeZoneRatio => DropPosition.Before,
            > 1 - EdgeZoneRatio => DropPosition.After,
            _ => DropPosition.Into,
        };
    }

    /// <summary>
    /// Traduce «este nodo y esta posición» a «esta rama y este índice». El índice se
    /// calcula sobre la lista de hermanos <em>sin</em> el nodo que se mueve, que es lo que
    /// espera el cálculo del movimiento; si no, mover un elemento hacia abajo dentro de su
    /// propia rama lo dejaría una posición más arriba de lo pedido.
    /// </summary>
    private (Guid? ParentId, int InsertIndex) ResolveTarget(
        PanelViewModel vm, NodeViewModel target, DropPosition drop)
    {
        if (drop == DropPosition.Into)
        {
            return (target.Id, int.MaxValue);
        }

        var parent = target.Parent;
        var siblings = (parent?.Children ?? vm.Roots)
            .Where(n => n.Id != _draggedNode?.Id)
            .ToList();

        var index = siblings.IndexOf(target);
        if (index < 0)
        {
            return (parent?.Id, int.MaxValue);
        }

        return (parent?.Id, drop == DropPosition.Before ? index : index + 1);
    }

    // ------------------------------------------------------------- Auto-desplegado

    private void UpdateAutoExpand(NodeViewModel target, DropPosition drop, bool isValid)
    {
        var candidate = drop == DropPosition.Into && isValid && target.IsBranch
                        && target.HasChildren && !target.IsExpanded
            ? target
            : null;

        if (ReferenceEquals(candidate, _autoExpandCandidate))
        {
            return;
        }

        _autoExpandCandidate = candidate;
        _autoExpandTimer.Stop();

        if (candidate is not null)
        {
            _autoExpandTimer.Start();
        }
    }

    private void OnAutoExpandTick(object? sender, EventArgs e)
    {
        _autoExpandTimer.Stop();

        if (_autoExpandCandidate is { } node)
        {
            node.IsExpanded = true;
        }
    }

    private void StopAutoExpand()
    {
        _autoExpandTimer.Stop();
        _autoExpandCandidate = null;
    }

    // ------------------------------------------------------------------- Adornos

    private void ShowAdorner(TreeViewItem item, DropPosition drop, bool isValid)
    {
        if (!ReferenceEquals(item, _adornedItem))
        {
            RemoveAdorner();

            var layer = AdornerLayer.GetAdornerLayer(item);
            if (layer is null)
            {
                return;
            }

            var accent = TryFindResource("AccentFillColorDefaultBrush") as Brush
                         ?? new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD4));

            _adorner = new InsertionAdorner(item, accent, isValid);
            _adornedItem = item;
            layer.Add(_adorner);
        }

        if (_adorner is null)
        {
            return;
        }

        _adorner.Position = drop;
        _adorner.HeaderHeight = GetHeaderHeight(item);
        _adorner.InvalidateVisual();
    }

    private void RemoveAdorner()
    {
        if (_adorner is not null && _adornedItem is not null)
        {
            AdornerLayer.GetAdornerLayer(_adornedItem)?.Remove(_adorner);
        }

        _adorner = null;
        _adornedItem = null;
    }

    /// <summary>
    /// Resalta la rama que recibirá los archivos que llegan de fuera. No hay línea de
    /// inserción porque un recurso nuevo siempre se añade al final de su rama.
    /// </summary>
    private void HighlightExternalTarget(NodeViewModel? target)
    {
        ClearDropHighlight();

        if (target is null)
        {
            return;
        }

        // Si se suelta sobre una hoja, el recurso entrará en la rama que la contiene: es
        // esa la que se resalta, para que el destino real quede a la vista.
        var branch = target.IsBranch ? target : target.Parent;

        if (branch is not null)
        {
            branch.IsDropTarget = true;
        }
    }

    private void ClearDropHighlight()
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        // Todas las filas, también las del tablero.
        //
        // Antes solo se recorría el árbol de arriba, y el kanban vive en su propia colección:
        // el resaltado que se pintaba sobre una columna al pasar el arrastre por encima no lo
        // apagaba nadie. De ahí que acabaran las tres columnas encendidas a la vez y el
        // tablero pareciera bloqueado.
        foreach (var node in vm.AllNodes)
        {
            if (node.IsDropTarget)
            {
                node.IsDropTarget = false;
            }

            if (node.IsInvalidDropTarget)
            {
                node.IsInvalidDropTarget = false;
            }
        }
    }

    private void EndDrag()
    {
        // La marca de apretado se enciende al bajar el botón del ratón y aquí es donde muere
        // cuando el gesto acaba siendo un arrastre.
        //
        // Sin esto se quedaba encendida para siempre: al empezar el arrastre, la fila pasa de
        // «pendiente» a «arrastrada», y quien apagaba la marca solo miraba las pendientes. El
        // resultado es el que se veía: la fila movida se quedaba en gris, con aspecto de
        // bloqueada, y el tablero parecía colgado.
        if (_draggedNode is { } arrastrado)
        {
            arrastrado.IsPressed = false;
        }

        _draggedNode = null;
        RemoveAdorner();
        ClearDropHighlight();
        StopAutoExpand();
    }
}
