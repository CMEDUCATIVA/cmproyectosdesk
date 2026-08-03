using System.Windows.Media;
using CMPROYECTOSDESK.Domain;
using Wpf.Ui.Controls;

namespace CMPROYECTOSDESK.App.ViewModels;

/// <summary>
/// Un resultado de búsqueda (§18).
///
/// Lleva su propia ruta jerárquica porque en una búsqueda el árbol no se ve, y sin ella
/// dos ramas llamadas «Nueva rama» serían indistinguibles.
/// </summary>
public sealed class SearchResultViewModel
{
    public SearchResultViewModel(NodeViewModel node, string breadcrumb)
    {
        ArgumentNullException.ThrowIfNull(node);

        Node = node;
        Breadcrumb = string.IsNullOrEmpty(breadcrumb) ? "En la raíz" : breadcrumb;
    }

    /// <summary>Nodo del árbol al que corresponde: comparte estado e icono con él.</summary>
    public NodeViewModel Node { get; }

    /// <summary>Ruta jerárquica del tipo «IMPLEMENTACIÓN BIM › DIVINFRA › OIR».</summary>
    public string Breadcrumb { get; }

    public string DisplayName => Node.DisplayName;

    public ImageSource? ShellIcon => Node.ShellIcon;

    public SymbolRegular Icon => Node.Icon;

    public ResourceState State => Node.State;

    public bool IsResource => Node.IsResource;

    public string TooltipText => Node.TooltipText;

    /// <summary>
    /// El resultado va a enseñar vista previa, así que su globo de texto sobra: los dos a la
    /// vez se solapan y el globo, que sale más tarde, acaba tapando la imagen. Es la misma
    /// regla que en el árbol.
    /// </summary>
    public bool HasLiveWindow => Node.HasLiveWindow;
}
