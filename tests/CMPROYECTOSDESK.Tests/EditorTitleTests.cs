using CMPROYECTOSDESK.Application.Services;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Sacar del título de un editor el nombre del proyecto abierto.
///
/// Los títulos de las pruebas son de ventanas reales del equipo: proyectos locales, uno por
/// SSH y otro dentro de un contenedor. Es lo que hay que reconocer para poder reabrirlos.
/// </summary>
public class EditorTitleTests
{
    [Theory]
    [InlineData("Welcome - ERP-DEEP - Visual Studio Code", "ERP-DEEP")]
    [InlineData("app.py - ERP-DEEP - Visual Studio Code", "ERP-DEEP")]
    [InlineData("● index.php - html - Visual Studio Code", "html")]
    [InlineData("main.rb - openproject [SSH: 192.168.1.62] - Visual Studio Code", "openproject")]
    [InlineData("x.ts - CINE - Visual Studio Code - Insiders", "CINE")]
    [InlineData("x.ts - CINE - VSCodium", "CINE")]
    // Un proyecto abierto sin ningún archivo delante: el título trae solo la carpeta, y ese
    // es el caso más normal de todos. Descartarlo por venir en un solo trozo era perderse
    // justo lo que se quería reconocer.
    [InlineData("ERP-DEEP - Visual Studio Code", "ERP-DEEP")]
    // Este también sale, aunque no sea ninguna carpeta: es un candidato, y quien conoce las
    // carpetas realmente abiertas lo descarta después. Aquí no se puede distinguir.
    [InlineData("Welcome - Visual Studio Code", "Welcome")]
    public void SacaElNombreDelProyecto(string titulo, string esperado) =>
        Assert.Equal(esperado, EditorTitle.WorkspaceNameOf(titulo));

    /// <summary>
    /// Títulos copiados de las ventanas reales del equipo, con el editor abierto como
    /// administrador y con proyectos remotos.
    ///
    /// Aquí es donde se vio el fallo que ninguna prueba inventada encontró: cuando el editor
    /// va elevado, Windows añade «[Administrator]» **detrás de su firma**, y la firma dejaba
    /// de coincidir. En este equipo eso significaba no reconocer ni una sola ventana.
    /// </summary>
    [Theory]
    [InlineData(
        "analiza y estudia nuestr… - openproject [SSH: 192.168.1.62] - Visual Studio Code [Administrator]",
        "openproject")]
    [InlineData(
        "Crear aplicación de Wind… - CINE - Visual Studio Code [Administrator]",
        "CINE")]
    [InlineData(
        "Configurar SEO y sugeren… - html [Container wordpress:latest (wordpress-pg440ss0wg00oc00ss0c8gw0) "
        + "@ 192.168.1.60] - Visual Studio Code [Administrator]",
        "html")]
    [InlineData(
        "ERP-DEEP - Visual Studio Code [Administrator]",
        "ERP-DEEP")]
    public void ReconoceLosTitulosRealesDelEquipo(string titulo, string esperado) =>
        Assert.Equal(esperado, EditorTitle.WorkspaceNameOf(titulo));

    [Theory]
    // Sin la firma del editor no hay nada que interpretar.
    [InlineData("Visual Studio Code")]
    // Y esto no es un editor.
    [InlineData("Documento1 - Word")]
    [InlineData("Presupuesto.xlsx - Excel")]
    [InlineData("")]
    [InlineData(null)]
    public void NoSeInventaUnProyectoCuandoNoLoHay(string? titulo) =>
        Assert.Null(EditorTitle.WorkspaceNameOf(titulo));

    // ------------------------------------------- La dirección de la carpeta abierta

    [Fact]
    public void UnaCarpetaLocalSeTraduceARutaDeWindows()
    {
        // Los dos puntos de la unidad vienen escapados, y por eso no se puede usar la
        // traducción de .NET: devolvería «/d:/…», con una barra de más y todas del revés.
        const string uri = "file:///d%3A/1-NUBE/ALMACENAMIENTO%20CENTRAL/ERP-DEEP";

        Assert.Equal("d:\\1-NUBE\\ALMACENAMIENTO CENTRAL\\ERP-DEEP", WorkspaceUri.LocalPathOf(uri));
        Assert.Equal("\"d:\\1-NUBE\\ALMACENAMIENTO CENTRAL\\ERP-DEEP\"", WorkspaceUri.LaunchArgumentOf(uri));
        Assert.Equal("ERP-DEEP", WorkspaceUri.NameOf(uri));
    }

    [Fact]
    public void UnaCarpetaRemotaViajaEntera()
    {
        // Un proyecto por SSH o dentro de un contenedor no tiene ruta local: se le pasa al
        // editor su propia dirección, que es lo único que sabe volver a abrir.
        const string uri = "vscode-remote://ssh-remote%2B192.168.1.62/opt/openproject";

        Assert.Null(WorkspaceUri.LocalPathOf(uri));
        Assert.Equal($"--folder-uri \"{uri}\"", WorkspaceUri.LaunchArgumentOf(uri));
        Assert.Equal("openproject", WorkspaceUri.NameOf(uri));
    }

    [Fact]
    public void EntreDosContenedoresConLaMismaCarpetaGanaElQueCoincideEnLoEspecifico()
    {
        // Caso real del equipo: dos contenedores con una carpeta «html» cada uno. Los dos
        // encajan en la palabra «wordpress», así que un sí o un no no basta y hay que
        // puntuar: la coincidencia buena es el identificador entero, no el prefijo.
        const string primero =
            "vscode-remote://attached-container%2B7b22636f6e7461696e65724e616d65223a222f776f726470726573"
            + "732d7067343430737330776730306f6330307373306338677730227d@ssh-remote%2B192.168.1.60/var/www/html";

        const string segundo =
            "vscode-remote://attached-container%2B7b22636f6e7461696e65724e616d65223a222f776f726470726573"
            + "732d706f63773863776f736b306f6767676f6b30636f636f6f30227d@ssh-remote%2B192.168.1.60/var/www/html";

        const string titulo =
            "Diagnóstico y limpieza d… - html [Container wordpress:latest "
            + "(wordpress-pocw8cwosk0ogggok0cocoo0) @ 192.168.1.60] - Visual Studio Code [Administrator]";

        var detalle = EditorTitle.DetailOf(titulo);

        Assert.Equal("html", EditorTitle.WorkspaceNameOf(titulo));
        Assert.True(
            WorkspaceUri.Score(segundo, detalle) > WorkspaceUri.Score(primero, detalle),
            "El contenedor nombrado en el título tiene que puntuar más que el otro.");
    }

    [Fact]
    public void SinDetalleTodosEmpatanACero()
    {
        const string uri = "file:///c%3A/trabajo/CINE";

        Assert.Equal(0, WorkspaceUri.Score(uri, null));
        Assert.Equal(0, WorkspaceUri.Score(uri, string.Empty));
    }

    [Fact]
    public void UnaCarpetaDentroDeUnContenedorTambienDaSuNombre()
    {
        const string uri =
            "vscode-remote://attached-container%2B7b22636f6e7461696e65724e616d65223a222f77702d31227d"
            + "@ssh-remote%2B192.168.1.60/var/www/html";

        Assert.Equal("html", WorkspaceUri.NameOf(uri));
        Assert.StartsWith("--folder-uri ", WorkspaceUri.LaunchArgumentOf(uri), StringComparison.Ordinal);
    }
}
