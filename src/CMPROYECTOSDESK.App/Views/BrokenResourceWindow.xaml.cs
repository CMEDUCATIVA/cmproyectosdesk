using System.Windows;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>Qué hacer con un recurso cuyo destino ha desaparecido (§15).</summary>
public enum BrokenResourceChoice
{
    Cancel,
    Locate,
    Keep,
    Remove,
}

/// <summary>
/// Diálogo de ruta rota. Ofrece las cuatro salidas del §15 y deja claro en cada una qué se
/// va a tocar: la diferencia entre «eliminar del panel» y «borrar el archivo» tiene que
/// quedar dicha, no supuesta.
/// </summary>
public partial class BrokenResourceWindow : Window
{
    public BrokenResourceWindow(string resourceName, string path, bool isFolder)
    {
        InitializeComponent();

        TitleText.Text = isFolder
            ? $"La carpeta de «{resourceName}» ya no está donde estaba"
            : $"El archivo de «{resourceName}» ya no está donde estaba";

        PathText.Text = path;
    }

    public BrokenResourceChoice Choice { get; private set; } = BrokenResourceChoice.Cancel;

    private void OnLocate(object sender, RoutedEventArgs e) => Finish(BrokenResourceChoice.Locate);

    private void OnKeep(object sender, RoutedEventArgs e) => Finish(BrokenResourceChoice.Keep);

    private void OnRemove(object sender, RoutedEventArgs e) => Finish(BrokenResourceChoice.Remove);

    private void OnCancel(object sender, RoutedEventArgs e) => Finish(BrokenResourceChoice.Cancel);

    private void Finish(BrokenResourceChoice choice)
    {
        Choice = choice;
        DialogResult = choice != BrokenResourceChoice.Cancel;
        Close();
    }
}
