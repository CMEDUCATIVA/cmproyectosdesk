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

/// <summary>Edicion del nombre de una fila (§7): cuando empieza, cuando acaba y como.</summary>
public partial class TreeExplorerView
{
    // ---------------------------------------------------------- Edición de nombre (§7)

    private void OnNameEditorVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is not TextBox box || !box.IsVisible)
        {
            return;
        }

        // El foco y la selección se piden en cuanto la caja existe de verdad en el árbol
        // visual; hacerlo antes no tendría efecto.
        _ = box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            box.Focus();
            box.SelectAll();
        });
    }

    /// <summary>
    /// Un doble clic **dentro** de la caja vuelve a marcar el nombre entero.
    ///
    /// Windows marcaría solo la palabra bajo el cursor, y aquí eso estorba más de lo que
    /// ayuda: si el gesto para empezar a renombrar ya es un doble clic, repetirlo tiene que
    /// hacer lo mismo que se vio al abrir —el nombre completo marcado, listo para escribir
    /// encima—. Los nombres del panel se sustituyen enteros, no se retocan por palabras.
    ///
    /// Quien quiera la selección por palabras la sigue teniendo: doble clic con el ratón
    /// quieto no, pero arrastrar sí, y Ctrl+A marca todo desde el teclado.
    /// </summary>
    private void OnNameEditorDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not TextBox box)
        {
            return;
        }

        box.SelectAll();

        // Se corta aquí: si el evento siguiera su camino, el propio cuadro de texto
        // seleccionaría la palabra justo después y desharía lo que acabamos de hacer.
        e.Handled = true;
    }

    private async void OnNameEditorKeyDown(object sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || box.DataContext is not NodeViewModel node)
        {
            return;
        }

        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await CommitRenameAsync(node, box.Text);
        }
        else if (e.Key == Key.Escape)
        {
            e.Handled = true;

            // Escape descarta: se recupera el nombre guardado.
            node.DisplayName = node.Model.CustomName;
            node.IsEditing = false;
            FocusTree();
        }
    }

    private async void OnNameEditorLostFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox { DataContext: NodeViewModel node } box && node.IsEditing)
        {
            // Perder el foco confirma, que es lo que espera cualquiera que haga clic fuera.
            await CommitRenameAsync(node, box.Text);
        }
    }

    private async Task CommitRenameAsync(NodeViewModel node, string text)
    {
        if (ViewModel is { } vm)
        {
            await vm.CommitRenameAsync(node, text);
        }

        FocusTree();
    }

    private void FocusTree()
    {
        _ = Dispatcher.BeginInvoke(DispatcherPriority.Input, () => Tree.Focus());
    }
}
