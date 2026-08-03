using System.Windows;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>Qué hacer al desactivar una rama completa (§12).</summary>
public enum BranchDeactivationChoice
{
    Cancel,
    MinimizeAll,
    CloseAll,
}

/// <summary>
/// Diálogo de desactivación de rama. No hay opción por defecto ni botón destacado a
/// propósito: cerrar diez programas de golpe es una acción con consecuencias, y conviene
/// que el usuario lea antes de pulsar (§12, §20).
/// </summary>
public partial class BranchDeactivationWindow : Window
{
    public BranchDeactivationWindow(string branchName, int resourceCount)
    {
        InitializeComponent();

        TitleText.Text = $"¿Qué hago con «{branchName}»?";
        SubtitleText.Text = resourceCount == 1
            ? "La rama contiene 1 recurso abierto."
            : $"La rama contiene {resourceCount} recursos.";
    }

    public BranchDeactivationChoice Choice { get; private set; } = BranchDeactivationChoice.Cancel;

    private void OnMinimize(object sender, RoutedEventArgs e) => Finish(BranchDeactivationChoice.MinimizeAll);

    private void OnClose(object sender, RoutedEventArgs e) => Finish(BranchDeactivationChoice.CloseAll);

    private void OnCancel(object sender, RoutedEventArgs e) => Finish(BranchDeactivationChoice.Cancel);

    private void Finish(BranchDeactivationChoice choice)
    {
        Choice = choice;
        DialogResult = choice != BranchDeactivationChoice.Cancel;
        Close();
    }
}
