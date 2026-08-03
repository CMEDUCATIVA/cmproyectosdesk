using System.Windows;
using CMPROYECTOSDESK.App.Services;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Pide la contraseña que exige el servidor antes de dejar ver el entorno.
///
/// La pide CMPROYECTOSDESK y no el navegador incrustado porque el navegador no la conserva de una
/// apertura a la siguiente: la guardaría en memoria y se perdería al cerrar la ventana. Con
/// este diálogo el usuario decide si quiere recordarla, y si dice que sí se guarda cifrada
/// con su cuenta de Windows.
/// </summary>
public partial class ServerCredentialsWindow : Window
{
    public ServerCredentialsWindow(string origin, bool previousFailed)
    {
        InitializeComponent();

        ExplanationText.Text =
            $"«{origin}» está protegido con una contraseña del propio servidor, distinta de " +
            "la de CMPROYECTOSBIM. Después de esta llegará la pantalla de acceso del entorno.";

        WrongText.Visibility = previousFailed ? Visibility.Visible : Visibility.Collapsed;

        Loaded += (_, _) => UserBox.Focus();
    }

    /// <summary>Lo escrito, o <c>null</c> si se canceló.</summary>
    public ServerCredential? Credential { get; private set; }

    /// <summary>El usuario ha pedido que se recuerde en este equipo.</summary>
    public bool Remember => RememberBox.IsChecked == true;

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        var user = UserBox.Text?.Trim() ?? string.Empty;

        if (user.Length == 0)
        {
            UserBox.Focus();
            return;
        }

        Credential = new ServerCredential(user, PasswordBox.Password);
        DialogResult = true;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => DialogResult = false;
}
