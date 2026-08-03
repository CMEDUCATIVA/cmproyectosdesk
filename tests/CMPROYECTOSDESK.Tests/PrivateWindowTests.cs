using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Reconocer una ventana de incógnito al vincularla.
///
/// Medido en este equipo con Chrome 150: el título que da Windows es «about:blank - Google
/// Chrome», sin ninguna pista, y el de la automatización es «about:blank - Google Chrome
/// (incógnito)». La marca solo está ahí, y solo en lo que la automatización **añade** al
/// título: buscarla en el nombre entero convertiría cualquier página sobre banca privada en
/// una ventana privada.
/// </summary>
public class PrivateWindowTests
{
    [Theory]
    [InlineData("about:blank - Google Chrome (incógnito)")]
    [InlineData("about:blank - Google Chrome (Incognito)")]
    [InlineData("about:blank - Google Chrome [InPrivate]")]
    [InlineData("about:blank - Google Chrome — Navegación privada")]
    public void La_marca_que_anade_la_automatizacion_delata_el_incognito(string automationName)
    {
        Assert.True(BrowserTabReader.LooksPrivate(
            automationName, "about:blank - Google Chrome"));
    }

    [Fact]
    public void Una_ventana_normal_no_lo_es()
    {
        Assert.False(BrowserTabReader.LooksPrivate(
            "about:blank - Google Chrome", "about:blank - Google Chrome"));
    }

    [Theory]
    [InlineData("Private Equity Report - Google Chrome")]
    [InlineData("Banca privada y patrimonios - Google Chrome")]
    [InlineData("Cómo funciona el modo incógnito - Google Chrome")]
    public void Una_pagina_que_habla_de_ello_no_cuenta(string title)
    {
        // Es el falso positivo evidente y el que más molestaría: reabrir sin sesión una
        // página normal deja al usuario fuera de su cuenta sin explicación.
        Assert.False(BrowserTabReader.LooksPrivate(title, title));
    }

    [Fact]
    public void Sin_nombre_de_automatizacion_no_se_presume_nada()
    {
        Assert.False(BrowserTabReader.LooksPrivate(null, "algo"));
        Assert.False(BrowserTabReader.LooksPrivate(string.Empty, "algo"));
    }

    [Fact]
    public void Si_los_nombres_no_casan_se_mira_la_cola()
    {
        // Otro navegador puede dar un nombre que no empieza por el título. La marca sigue
        // yendo al final, así que ahí se busca.
        Assert.True(BrowserTabReader.LooksPrivate(
            "Ventana de exploración InPrivate", "otra cosa distinta"));
    }

    [Fact]
    public void El_modo_privado_viaja_con_el_recurso()
    {
        var normal = ResourceFactory.FromUrl("https://ejemplo.com");
        var privada = ResourceFactory.FromUrl("https://ejemplo.com", privateWindow: true);

        Assert.False(normal.OpenInPrivateWindow);
        Assert.True(privada.OpenInPrivateWindow);
    }

    [Fact]
    public void Lo_señalado_lleva_la_marca_hasta_el_recurso()
    {
        // La estructura que devuelve el resolutor tiene que poder decirlo; si se perdiera
        // aquí, daría igual detectarlo.
        var contenido = new PickedContent(PickedContentKind.WebPage, "https://ejemplo.com", true);

        Assert.True(contenido.IsPrivate);
        Assert.False(new PickedContent(PickedContentKind.WebPage, "https://ejemplo.com").IsPrivate);
    }

    /// <summary>Catálogo de mentira: un solo «navegador», que es el Bloc de notas.</summary>
    private sealed class FakeCatalog(string executable) : IBrowserCatalog
    {
        public IReadOnlyList<BrowserInfo> GetInstalledBrowsers() =>
        [
            new BrowserInfo
            {
                Key = "prueba",
                DisplayName = "Navegador de prueba",
                ExecutablePath = executable,
                IsDefault = true,
                IsChromium = true,
            },
        ];

        public IReadOnlyList<string> GetProfiles(BrowserInfo browser) => [];
    }

    private static ShellIconProvider Provider() =>
        new(new FakeCatalog(@"C:\Windows\System32\notepad.exe"),
            NullLogger<ShellIconProvider>.Instance);

    [Fact]
    public void Una_pagina_normal_toma_el_icono_del_navegador()
    {
        // Era lo que faltaba: sin icono real, media lista se quedaba con el mismo globo gris.
        //
        // Se comprueba que la página va a buscar **el icono del ejecutable del navegador**, y
        // no que el shell haya sabido darlo: pedirle iconos al shell desde un hilo del banco
        // de pruebas falla de vez en cuando, y esa intermitencia no dice nada del programa.
        var provider = Provider();

        var delNavegador = provider.GetIcon(@"C:\Windows\System32\notepad.exe", false);
        var deLaPagina = provider.GetIcon(ResourceFactory.FromUrl("https://ejemplo.com"));

        Assert.Same(delNavegador, deLaPagina);
    }

    [Fact]
    public void Una_pagina_privada_se_queda_sin_icono_del_sistema()
    {
        // A propósito: así la interfaz le pone su propio símbolo, que es lo que avisa de que
        // se abrirá sin sesión.
        var icono = Provider().GetIcon(
            ResourceFactory.FromUrl("https://ejemplo.com", privateWindow: true));

        Assert.Null(icono);
    }
}

