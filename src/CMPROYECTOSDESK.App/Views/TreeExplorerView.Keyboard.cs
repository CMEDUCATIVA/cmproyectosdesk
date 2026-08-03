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
/// Teclado y seleccion: el buscador, las teclas del arbol y el doble clic que renombra.
/// </summary>
public partial class TreeExplorerView
{
    // ------------------------------------------------------------ Selección y teclado

    // -------------------------------------------------------------- Búsqueda (§18)

    private void OnSearchBoxKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Escape:
                // Escape vacía el buscador y devuelve el foco al árbol: salir de la
                // búsqueda tiene que costar una sola tecla.
                vm.ClearSearchCommand.Execute(null);
                FocusTree();
                e.Handled = true;
                break;

            case Key.Down when vm.SearchResults.Count > 0:
                SearchList.Focus();
                SearchList.SelectedIndex = 0;
                e.Handled = true;
                break;

            case Key.Enter when vm.SearchResults.Count > 0:
                vm.RevealInTreeCommand.Execute(vm.SearchResults[0]);
                e.Handled = true;
                break;
        }
    }

    private void OnSearchResultDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ViewModel is { } vm && SearchList.SelectedItem is ViewModels.SearchResultViewModel result)
        {
            vm.RevealInTreeCommand.Execute(result);
        }
    }

    private void OnTreeSelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
    {
        if (ViewModel is { } vm)
        {
            vm.SelectedNode = e.NewValue as NodeViewModel;
        }
    }

    private void OnTreeKeyDown(object sender, KeyEventArgs e)
    {
        if (ViewModel is not { } vm || vm.SelectedNode is not { } selected)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.F2 when selected.CanRename:
                selected.IsEditing = true;
                e.Handled = true;
                break;

            case Key.Delete:
                vm.DeleteCommand.Execute(selected);
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Dos clics renombran, tanto en ramas como en recursos (§7). El entorno común no se
    /// renombra: es el rótulo de una sección del programa, no una etiqueta del usuario.
    ///
    /// Renombrar solo cambia la etiqueta del panel: el archivo, la carpeta o la página de
    /// destino no se tocan nunca.
    /// </summary>
    private void OnTreeItemDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // El doble clic solo actúa sobre la fila pulsada, no sobre una hija.
        if (sender is not TreeViewItem { IsSelected: true } item
            || item.DataContext is not NodeViewModel node)
        {
            return;
        }

        // Y solo sobre el texto del nombre. Antes valía cualquier punto de la fila —el icono,
        // el distintivo, el hueco de la derecha—, y ahí el doble clic no significa renombrar:
        // significa que alguien ha pulsado dos veces con prisa. Abrir la caja de edición por
        // eso obliga a pulsar Escape para salir de un sitio al que no se quería entrar.
        if (!IsNameArea((DependencyObject)e.OriginalSource))
        {
            return;
        }

        // El segundo clic anula la acción que había quedado pendiente del primero.
        CancelPendingClick();
        e.Handled = true;

        if (node.CanRename)
        {
            node.IsEditing = true;
        }
    }

    /// <summary>
    /// Despliega el menú de tipos de recurso bajo el botón. Se hace en código porque un
    /// botón de WPF no tiene desplegable propio y abrir su menú contextual con el clic
    /// izquierdo es la forma más simple de conseguir el comportamiento esperado.
    /// </summary>
    private void OnAddResourceClicked(object sender, RoutedEventArgs e)
    {
        if (AddResourceMenu is null)
        {
            return;
        }

        AddResourceMenu.PlacementTarget = AddResourceButton;
        AddResourceMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        AddResourceMenu.DataContext = DataContext;
        AddResourceMenu.IsOpen = true;
    }


    // ---------------------------------------------------------------- Expansión (§9)

    private async void OnTreeItemExpanded(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: NodeViewModel node } && ViewModel is { } vm)
        {
            await vm.SetExpandedAsync(node, true);
        }
    }

    private async void OnTreeItemCollapsed(object sender, RoutedEventArgs e)
    {
        if (sender is TreeViewItem { DataContext: NodeViewModel node } && ViewModel is { } vm)
        {
            await vm.SetExpandedAsync(node, false);
        }
    }
}
