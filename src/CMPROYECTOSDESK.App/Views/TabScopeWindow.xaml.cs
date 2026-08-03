using System.Windows;

namespace CMPROYECTOSDESK.App.Views;

/// <summary>Qué parte de una ventana de navegador se vincula (§14).</summary>
public enum TabScopeChoice
{
    Cancel,

    /// <summary>Solo la pestaña que está a la vista.</summary>
    CurrentPage,

    /// <summary>La ventana entera, con todas sus pestañas.</summary>
    WholeGroup,
}

/// <summary>
/// Pregunta si se vincula la pestaña actual o la ventana entera.
///
/// La regla del panel era «un vínculo es una cosa individual», y sigue siéndolo: un grupo es
/// **una** cosa, una ventana de navegador con lo que tenía dentro. Lo que no se hace es
/// decidirlo por el usuario, porque las dos respuestas son razonables y solo él sabe cuál
/// quiere esta vez.
///
/// Tampoco hay opción destacada: leer cuarenta pestañas tarda y se ve, así que conviene que
/// lea antes de pulsar.
/// </summary>
public partial class TabScopeWindow : Window
{
    public TabScopeWindow(int tabCount, int maxTabs)
    {
        InitializeComponent();

        TitleText.Text = "¿Qué vinculo de esta ventana?";
        SubtitleText.Text = $"El navegador tiene {tabCount} pestañas abiertas.";

        PageText.Text = "Solo la página que estás viendo";
        GroupText.Text = tabCount > maxTabs
            ? $"El grupo entero (las primeras {maxTabs} de {tabCount})"
            : $"El grupo entero ({tabCount} pestañas)";

        GroupHint.Text = "Se vincula como una sola fila. Al abrirla, una ventana con todas dentro.";

        // Medido en este equipo con Chrome: 10 pestañas en 996 ms, o sea unos 100 ms cada
        // una entre seleccionarla y que el navegador repinte su barra de direcciones.
        var seconds = Math.Max(1, Math.Min(tabCount, maxTabs) / 10);

        WarningText.Text = tabCount > maxTabs
            ? $"Leer el grupo tarda unos {seconds} segundos y verás el navegador pasar por " +
              $"sus pestañas. De {tabCount} solo se guardan las primeras {maxTabs}: no hay " +
              "forma de leerlas todas sin que la espera deje de compensar."
            : $"Leer el grupo tarda unos {seconds} segundos y verás el navegador pasar por " +
              "sus pestañas. Al terminar se deja puesta la que tenías.";
    }

    public TabScopeChoice Choice { get; private set; } = TabScopeChoice.Cancel;

    private void OnCurrentPage(object sender, RoutedEventArgs e) => Finish(TabScopeChoice.CurrentPage);

    private void OnWholeGroup(object sender, RoutedEventArgs e) => Finish(TabScopeChoice.WholeGroup);

    private void OnCancel(object sender, RoutedEventArgs e) => Finish(TabScopeChoice.Cancel);

    private void Finish(TabScopeChoice choice)
    {
        Choice = choice;
        DialogResult = choice != TabScopeChoice.Cancel;
        Close();
    }
}
