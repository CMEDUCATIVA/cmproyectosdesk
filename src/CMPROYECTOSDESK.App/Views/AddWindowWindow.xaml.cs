using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>
/// Pantalla «Agregar ventana abierta» (§16).
///
/// Es la respuesta al hecho de que Windows no permite arrastrar una ventana a otra
/// aplicación: si no se puede traer la ventana hasta el panel, se trae la lista de ventanas
/// hasta el usuario. Cada entrada muestra lo suficiente para distinguirla —icono, título,
/// programa, monitor y estado— porque con seis ventanas de Chrome abiertas el título por sí
/// solo no basta.
/// </summary>
public partial class AddWindowWindow : Window
{
    private readonly IWindowScanner _scanner;
    private readonly ShellIconProvider _icons;

    public AddWindowWindow(IWindowScanner scanner, ShellIconProvider icons)
    {
        ArgumentNullException.ThrowIfNull(scanner);
        ArgumentNullException.ThrowIfNull(icons);

        InitializeComponent();

        _scanner = scanner;
        _icons = icons;

        LoadWindows();
    }

    /// <summary>Recurso creado a partir de la ventana elegida. Solo tiene valor si se aceptó.</summary>
    public WorkspaceResource? Resource { get; private set; }

    /// <summary>Nombre personalizado elegido (§7).</summary>
    public string ResourceName { get; private set; } = string.Empty;

    private void LoadWindows()
    {
        var items = _scanner.GetWindows()
            .Select(w => new WindowPickerItem(w, _icons.GetIcon(w.ExecutablePath ?? string.Empty, false)))
            .ToList();

        WindowList.ItemsSource = items;

        HintText.Text = items.Count == 0
            ? "No se ha encontrado ninguna ventana. Abre algún programa y pulsa «Actualizar lista»."
            : $"{items.Count} ventanas encontradas, ordenadas de la más reciente a la más antigua.";
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var item = WindowList.SelectedItem as WindowPickerItem;

        AcceptButton.IsEnabled = item is not null;

        if (item is null)
        {
            return;
        }

        // El título actual se propone como nombre, ya limpio del nombre del programa.
        NameBox.Text = CMPROYECTOSDESK.Application.Services.ResourceFactory.SuggestWindowName(item.Window);

        HintText.Text = item.Window.IsElevated
            ? "Esta ventana pertenece a un programa ejecutado como administrador. CMPROYECTOSDESK podrá recordarla, pero Windows no le permitirá minimizarla ni cerrarla."
            : $"Programa: {item.Window.ProcessName} · {item.Window.MonitorDeviceName ?? "monitor desconocido"}";
    }

    private void OnListDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (WindowList.SelectedItem is WindowPickerItem)
        {
            OnAccept(sender, new RoutedEventArgs());
        }
    }

    private void OnRefresh(object sender, RoutedEventArgs e) => LoadWindows();

    private void OnAccept(object sender, RoutedEventArgs e)
    {
        if (WindowList.SelectedItem is not WindowPickerItem item)
        {
            return;
        }

        var window = item.Window;

        // El recurso lo construye la fábrica, la misma que usa la elección señalando con el
        // ratón: dos caminos que dan de alta la misma cosa deben producirla igual.
        Resource = CMPROYECTOSDESK.Application.Services.ResourceFactory.FromWindow(window);

        ResourceName = string.IsNullOrWhiteSpace(NameBox.Text)
            ? window.Title
            : NameBox.Text.Trim();

        DialogResult = true;
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

}

/// <summary>Una ventana tal y como se muestra en la lista del selector.</summary>
public sealed class WindowPickerItem
{
    public WindowPickerItem(WindowReference window, ImageSource? icon)
    {
        Window = window;
        Icon = icon;
    }

    public WindowReference Window { get; }

    public ImageSource? Icon { get; }

    public string Title => string.IsNullOrWhiteSpace(Window.Title) ? "(sin título)" : Window.Title;

    public string Details =>
        $"{Window.ProcessName} · {Window.MonitorDeviceName ?? "?"} · {Window.Bounds.Width}×{Window.Bounds.Height}";

    public string StateText => Window switch
    {
        { IsElevated: true } => "Elevada",
        { IsMinimized: true } => "Minimizada",
        { IsMaximized: true } => "Maximizada",
        _ => "Visible",
    };
}
