using System.Windows;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Alta de una página web con navegador y perfil (§14).
///
/// La lista de navegadores se lee del sistema en cada apertura: si el usuario instala uno
/// nuevo, aparece sin tener que reiniciar CMPROYECTOSDESK.
/// </summary>
public partial class AddWebPageWindow : Window
{
    private readonly IBrowserCatalog _browsers;

    public AddWebPageWindow(IBrowserCatalog browsers)
    {
        ArgumentNullException.ThrowIfNull(browsers);

        InitializeComponent();
        _browsers = browsers;

        LoadBrowsers();
        Loaded += (_, _) => UrlBox.Focus();
    }

    /// <summary>Recurso configurado por el usuario. Solo tiene valor si el diálogo se aceptó.</summary>
    public WorkspaceResource? Resource { get; private set; }

    /// <summary>Nombre personalizado elegido (§7).</summary>
    public string ResourceName { get; private set; } = string.Empty;

    private void LoadBrowsers()
    {
        var items = new List<BrowserInfo>
        {
            // Primera opción: dejar que decida Windows. Es la que menos puede fallar.
            new()
            {
                Key = BrowserInfo.SystemDefaultKey,
                DisplayName = "Navegador predeterminado de Windows",
                ExecutablePath = string.Empty,
                IsChromium = false,
            },
        };

        items.AddRange(_browsers.GetInstalledBrowsers());

        BrowserBox.ItemsSource = items;
        BrowserBox.SelectedIndex = 0;
    }

    private void OnBrowserChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (BrowserBox.SelectedItem is not BrowserInfo browser
            || browser.Key == BrowserInfo.SystemDefaultKey)
        {
            ProfileBox.ItemsSource = null;
            ProfileBox.IsEnabled = false;
            return;
        }

        var profiles = _browsers.GetProfiles(browser);

        ProfileBox.ItemsSource = profiles;
        ProfileBox.IsEnabled = profiles.Count > 0;
        ProfileBox.SelectedIndex = profiles.Count > 0 ? 0 : -1;
    }

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        var url = UrlBox.Text?.Trim();

        if (string.IsNullOrWhiteSpace(url))
        {
            ShowError("Escribe una dirección.");
            return;
        }

        var normalized = UrlNormalizer.Normalize(url);

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            ShowError("Esa dirección no parece válida. Debe empezar por http:// o https://");
            return;
        }

        var browser = BrowserBox.SelectedItem as BrowserInfo;
        var browserKey = browser is null || browser.Key == BrowserInfo.SystemDefaultKey ? null : browser.Key;

        Resource = ResourceFactory.FromUrl(normalized, browserKey, ProfileBox.SelectedItem as string);
        Resource.OpenInAppMode = AppModeBox.IsChecked == true;

        ResourceName = string.IsNullOrWhiteSpace(NameBox.Text)
            ? ResourceFactory.SuggestName(Resource)
            : NameBox.Text.Trim();

        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
