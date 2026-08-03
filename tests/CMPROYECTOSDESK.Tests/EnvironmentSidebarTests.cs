using System.Text.Json;
using CMPROYECTOSDESK.Application.Services;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Lectura del menú lateral del proyecto.
///
/// Las muestras imitan lo que devuelve el guion que recorre el menú en la página: nombre,
/// dirección y a cuántas listas de profundidad está cada enlace. Lo que se prueba es el
/// criterio: quedarse con el primer nivel, descartar lo que no es un módulo del proyecto y
/// no inventar nada cuando no se ha podido leer.
/// </summary>
public class EnvironmentSidebarTests
{
    private const string Base = "https://cmproyectos.cmeducativa.es/";

    private static string Payload(params string[] items) =>
        "{ \"items\": [ " + string.Join(",", items) + " ] }";

    private static string Item(string name, string href, int depth) =>
        "{ \"name\": " + JsonSerializer.Serialize(name)
        + ", \"href\": " + JsonSerializer.Serialize(href)
        + ", \"depth\": " + depth + " }";

    [Fact]
    public void Se_leen_los_modulos_del_primer_nivel()
    {
        // Módulos reales de esta instalación, incluidos los que no existen en OpenProject
        // original: son justo los que ninguna lista escrita de antemano podría acertar.
        var json = Payload(
            Item("Resumen", "/projects/cmeducativa-1/", 1),
            Item("IA colaborativa", "/projects/cmeducativa-1/ia", 1),
            Item("Gestor de Costos", "/projects/cmeducativa-1/costos", 1),
            Item("WhatsApp", "/projects/cmeducativa-1/whatsapp", 1));

        var modules = EnvironmentSidebar.Read(json, Base);

        Assert.Equal(4, modules.Count);
        Assert.Equal("Resumen", modules[0].Name);
        Assert.Equal("https://cmproyectos.cmeducativa.es/projects/cmeducativa-1/", modules[0].Url);
        Assert.Equal("IA colaborativa", modules[1].Name);
        Assert.Equal("WhatsApp", modules[3].Name);
    }

    [Fact]
    public void Se_conserva_el_orden_del_menu()
    {
        var json = Payload(
            Item("Tercero", "/projects/x/c", 1),
            Item("Primero", "/projects/x/a", 1),
            Item("Segundo", "/projects/x/b", 1));

        var names = EnvironmentSidebar.Read(json, Base).Select(m => m.Name).ToArray();

        Assert.Equal(["Tercero", "Primero", "Segundo"], names);
    }

    [Fact]
    public void Los_submenus_se_quedan_fuera()
    {
        // Los apartados con flecha despliegan hijos. En el panel se refleja lo que se ve sin
        // desplegar nada, que es lo que el usuario reconoce como «los módulos».
        var json = Payload(
            Item("Paquetes de trabajo", "/projects/x/work_packages", 1),
            Item("Todos abiertos", "/projects/x/work_packages?query_id=1", 2),
            Item("Asignados a mí", "/projects/x/work_packages?query_id=2", 2));

        var modules = EnvironmentSidebar.Read(json, Base);

        Assert.Single(modules);
        Assert.Equal("Paquetes de trabajo", modules[0].Name);
    }

    [Fact]
    public void El_primer_nivel_no_se_supone_que_sea_uno()
    {
        // Según la versión, el menú envuelve los enlaces en una lista o en dos. El criterio
        // es «el menos anidado que haya», no un número fijo.
        var json = Payload(
            Item("Resumen", "/projects/x/", 2),
            Item("Wiki", "/projects/x/wiki", 2),
            Item("Una página", "/projects/x/wiki/algo", 3));

        var modules = EnvironmentSidebar.Read(json, Base);

        Assert.Equal(2, modules.Count);
    }

    [Fact]
    public void Lo_que_no_lleva_a_un_proyecto_se_descarta()
    {
        var json = Payload(
            Item("Tableros", "/projects/x/boards", 1),
            Item("Mi cuenta", "/my/account", 1),
            Item("Ayuda", "https://ayuda.example.com", 1),
            Item("Desplegar", "#", 1),
            Item("Escribir", "mailto:alguien@example.com", 1));

        var modules = EnvironmentSidebar.Read(json, Base);

        Assert.Single(modules);
        Assert.Equal("Tableros", modules[0].Name);
    }

    [Fact]
    public void Un_enlace_sin_texto_se_descarta()
    {
        // Son los botones de añadir y los de plegar: llevan icono y ningún nombre.
        var json = Payload(
            Item("", "/projects/x/work_packages/new", 1),
            Item("Wiki", "/projects/x/wiki", 1));

        Assert.Single(EnvironmentSidebar.Read(json, Base));
    }

    [Fact]
    public void Los_repetidos_se_quitan_conservando_el_primero()
    {
        var json = Payload(
            Item("Resumen", "/projects/x/", 1),
            Item("Ir al resumen", "/projects/x/", 1));

        var modules = EnvironmentSidebar.Read(json, Base);

        Assert.Single(modules);
        Assert.Equal("Resumen", modules[0].Name);
    }

    [Fact]
    public void Una_direccion_absoluta_se_respeta()
    {
        var json = Payload(Item("Wiki", "https://cmproyectos.cmeducativa.es/projects/x/wiki", 1));

        Assert.Equal(
            "https://cmproyectos.cmeducativa.es/projects/x/wiki",
            EnvironmentSidebar.Read(json, Base)[0].Url);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no soy json")]
    [InlineData("{}")]
    [InlineData("""{ "items": [] }""")]
    [InlineData("""{ "items": "esto no es una lista" }""")]
    public void Sin_menu_legible_no_se_inventa_nada(string json)
    {
        // Es la regla importante: preferimos quedarnos sin módulos a llenar el panel de
        // enlaces que no son los de este proyecto.
        Assert.Empty(EnvironmentSidebar.Read(json, Base));
    }

    [Fact]
    public void Sin_direccion_base_valida_no_se_devuelve_nada()
    {
        var json = Payload(Item("Wiki", "/projects/x/wiki", 1));

        Assert.Empty(EnvironmentSidebar.Read(json, "no es una dirección"));
    }

    [Theory]
    [InlineData("https://cmproyectos.cmeducativa.es/", "cmeducativa-1")]
    [InlineData("https://cmproyectos.cmeducativa.es", "cmeducativa-1")]
    [InlineData("cmproyectos.cmeducativa.es/", "/cmeducativa-1/")]
    public void La_portada_del_proyecto_tolera_barras_de_mas(string baseUrl, string project)
    {
        Assert.Equal(
            "https://cmproyectos.cmeducativa.es/projects/cmeducativa-1/",
            EnvironmentSidebar.ProjectUrl(baseUrl, project));
    }
}
