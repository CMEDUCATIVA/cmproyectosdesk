using CMPROYECTOSDESK.Application.Services;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Lectura de las respuestas del entorno.
///
/// Las muestras reproducen el formato real de la API v3: una colección con
/// <c>_embedded.elements</c> y un total, y un usuario con <c>login</c>. Lo que se prueba
/// aquí es sobre todo la tolerancia: el panel no puede caerse porque el servidor devuelva
/// algo distinto de lo previsto.
/// </summary>
public class EnvironmentApiTests
{
    [Fact]
    public void Un_usuario_con_login_cuenta_como_sesion_iniciada()
    {
        const string json = """
            { "_type": "User", "id": 7, "name": "Carlos M", "login": "carlos", "admin": false }
            """;

        Assert.Equal("Carlos M", EnvironmentApi.ReadSignedInUser(json));
    }

    [Fact]
    public void Sin_login_no_hay_sesion_aunque_haya_usuario()
    {
        // Es lo que devuelve un entorno que permite el acceso anónimo: hay usuario, pero
        // no hay nadie identificado detrás.
        const string json = """
            { "_type": "User", "id": 4, "name": "Anonymous", "login": "" }
            """;

        Assert.Null(EnvironmentApi.ReadSignedInUser(json));
    }

    [Fact]
    public void Si_falta_el_nombre_se_usa_el_login()
    {
        const string json = """{ "_type": "User", "login": "carlos" }""";

        Assert.Equal("carlos", EnvironmentApi.ReadSignedInUser(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no soy json")]
    [InlineData("[1, 2, 3]")]
    [InlineData("""{"errorIdentifier":"urn:openproject-org:api:v3:errors:Unauthenticated"}""")]
    public void Una_respuesta_ilegible_no_es_una_sesion(string json)
    {
        Assert.Null(EnvironmentApi.ReadSignedInUser(json));
    }

    [Fact]
    public void Se_leen_los_proyectos_de_una_coleccion()
    {
        const string json = """
            {
              "_type": "Collection",
              "total": 2,
              "count": 2,
              "_embedded": {
                "elements": [
                  { "_type": "Project", "id": 1, "identifier": "cmeducativa-1",
                    "name": "1-2-CMEDUCATIVA", "active": true },
                  { "_type": "Project", "id": 2, "identifier": "divinfra",
                    "name": "DIVINFRA", "active": true }
                ]
              }
            }
            """;

        var projects = EnvironmentApi.ReadProjects(json);

        Assert.Equal(2, projects.Count);
        Assert.Equal("cmeducativa-1", projects[0].Identifier);
        Assert.Equal("1-2-CMEDUCATIVA", projects[0].Name);
        Assert.Equal(2, EnvironmentApi.ReadTotal(json));
    }

    [Fact]
    public void Los_proyectos_archivados_se_descartan()
    {
        const string json = """
            {
              "total": 2,
              "_embedded": { "elements": [
                { "identifier": "vivo", "name": "Vivo", "active": true },
                { "identifier": "viejo", "name": "Viejo", "active": false }
              ] }
            }
            """;

        var projects = EnvironmentApi.ReadProjects(json);

        Assert.Single(projects);
        Assert.Equal("vivo", projects[0].Identifier);
    }

    [Fact]
    public void Un_proyecto_sin_identificador_se_ignora()
    {
        // Sin identificador no se pueden construir las direcciones de sus módulos, así que
        // ofrecerlo en la lista sería ofrecer algo que no llevaría a ninguna parte.
        const string json = """
            { "_embedded": { "elements": [ { "name": "Sin identificador" } ] } }
            """;

        Assert.Empty(EnvironmentApi.ReadProjects(json));
    }

    [Fact]
    public void Un_proyecto_sin_nombre_se_muestra_por_su_identificador()
    {
        const string json = """{ "_embedded": { "elements": [ { "identifier": "obras" } ] } }""";

        Assert.Equal("obras", EnvironmentApi.ReadProjects(json)[0].Name);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("no soy json")]
    [InlineData("""{ "_embedded": { "elements": "esto no es una lista" } }""")]
    public void Una_coleccion_ilegible_da_una_lista_vacia(string json)
    {
        Assert.Empty(EnvironmentApi.ReadProjects(json));
        Assert.Equal(0, EnvironmentApi.ReadTotal(json));
    }

    [Fact]
    public void La_pagina_de_proyectos_empieza_en_uno()
    {
        // En esta API «offset» es el número de página, no un desplazamiento en elementos:
        // pedir la página 0 no devolvería nada.
        Assert.Contains("offset=1", EnvironmentApi.ProjectsPath(0));
        Assert.Contains("offset=3", EnvironmentApi.ProjectsPath(3));
        Assert.Contains($"pageSize={EnvironmentApi.PageSize}", EnvironmentApi.ProjectsPath(1));
    }

    [Theory]
    [InlineData("https://cmproyectos.cmeducativa.es/", "https://cmproyectos.cmeducativa.es")]
    [InlineData("https://erp.cmeducativa.es/projects/uno/wp", "https://erp.cmeducativa.es")]
    [InlineData("http://localhost:8080/algo", "http://localhost:8080")]
    public void El_origen_es_el_servidor_sin_ruta(string url, string expected)
    {
        Assert.Equal(expected, EnvironmentApi.OriginOf(url));
    }

    [Theory]
    [InlineData("no es una dirección")]
    [InlineData("file:///C:/algo")]
    [InlineData("")]
    public void Lo_que_no_es_una_direccion_web_no_tiene_origen(string url)
    {
        Assert.Null(EnvironmentApi.OriginOf(url));
    }

    [Fact]
    public void Dos_paginas_del_mismo_servidor_comparten_origen()
    {
        Assert.True(EnvironmentApi.SameOrigin(
            "https://erp.cmeducativa.es/login", "https://erp.cmeducativa.es/"));

        // Un proveedor de identidad externo es otro servidor: preguntarle por la sesión
        // del entorno no tendría sentido.
        Assert.False(EnvironmentApi.SameOrigin(
            "https://accounts.google.com/signin", "https://erp.cmeducativa.es/"));

        Assert.False(EnvironmentApi.SameOrigin(null, "https://erp.cmeducativa.es/"));
    }
}
