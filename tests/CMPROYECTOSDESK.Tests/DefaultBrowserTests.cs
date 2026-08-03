using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// El navegador predeterminado de esta máquina.
///
/// Es una prueba que depende del equipo, y va a propósito: el fallo que descubrió —comparar
/// «Google Chrome» con «chrome.exe» y no marcar ninguno— no se veía en ninguna prueba de
/// laboratorio, solo mirando el registro de verdad. Si algún día se ejecuta en una máquina
/// sin navegador predeterminado, se salta en vez de fallar.
/// </summary>
public class DefaultBrowserTests
{
    [Fact]
    public void Hay_un_navegador_predeterminado()
    {
        var catalogo = new BrowserCatalog(NullLogger<BrowserCatalog>.Instance);
        var navegadores = catalogo.GetInstalledBrowsers();

        if (navegadores.Count == 0)
        {
            return;
        }

        var predeterminado = navegadores.Count(b => b.IsDefault);

        Assert.True(
            predeterminado == 1,
            $"Se esperaba un predeterminado y hay {predeterminado} de {navegadores.Count}.");
    }

    // Aquí había una segunda comprobación —que la página tomara de verdad el icono del
    // navegador— y se ha quitado, no por incómoda sino por engañosa: pedirle un icono al
    // shell desde un hilo del banco de pruebas falla de vez en cuando, y esa intermitencia
    // no dice nada del programa, que los pide desde el hilo de interfaz. La lógica del icono
    // se comprueba en PrivateWindowTests con un catálogo de mentira, que sí es determinista.
}
