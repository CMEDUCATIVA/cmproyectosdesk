using System.Windows;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Confirmación de «quitar del panel» (§19).
///
/// Es una ventana propia y no un cuadro de mensaje del sistema por dos motivos. El primero
/// es funcional: el panel es una ventana siempre visible, y un cuadro de mensaje sin dueño
/// aparecía detrás de él —el usuario pulsaba eliminar y no ocurría nada visible—. El
/// segundo es de fondo: hace falta espacio para explicar que esto **no borra archivos**,
/// y esa explicación no cabe en un cuadro de mensaje sin quedar apelotonada.
/// </summary>
public partial class ConfirmDetachWindow : Window
{
    public ConfirmDetachWindow(string name, int childCount, string? target)
    {
        InitializeComponent();

        TitleText.Text = $"¿Quitar «{name}» del panel?";

        // El nombre del producto sale de un único sitio: escribirlo a mano en cada texto es
        // justo lo que hizo que quedara un «CMPROYECTOSDESK» suelto tras el cambio de marca.
        ExplanationText.Text =
            $"{AppInfo.DisplayName} solo guarda accesos a tus cosas, no las cosas. Al quitar esto " +
            "del panel, los archivos, las carpetas y las páginas siguen exactamente donde están; " +
            "lo único que desaparece es el atajo que tenías aquí.";

        ScopeText.Text = childCount switch
        {
            0 => "Se quitará esta ficha.",
            1 => "Se quitará junto con el elemento que contiene.",
            _ => $"Se quitará junto con los {childCount} elementos que contiene.",
        };

        if (string.IsNullOrWhiteSpace(target))
        {
            TargetText.Visibility = Visibility.Collapsed;
        }
        else
        {
            TargetText.Text = $"Seguirá en su sitio:  {target}";
        }
    }

    private void OnConfirm(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
