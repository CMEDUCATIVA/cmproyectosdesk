using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>Clasificación de recursos por su origen (§6).</summary>
public class ResourceFactoryTests
{
    [Theory]
    [InlineData(@"C:\docs\informe.docx", ResourceType.WordDocument)]
    [InlineData(@"C:\docs\INFORME.DOCX", ResourceType.WordDocument)]
    [InlineData(@"C:\docs\matriz.xlsx", ResourceType.ExcelWorkbook)]
    [InlineData(@"C:\docs\datos.csv", ResourceType.ExcelWorkbook)]
    [InlineData(@"C:\docs\clase.pptx", ResourceType.PowerPointPresentation)]
    [InlineData(@"C:\docs\norma.pdf", ResourceType.PdfDocument)]
    [InlineData(@"C:\apps\programa.exe", ResourceType.Application)]
    [InlineData(@"C:\apps\atajo.lnk", ResourceType.Application)]
    [InlineData(@"C:\scripts\tarea.bat", ResourceType.CustomCommand)]
    [InlineData(@"C:\otros\archivo.xyz", ResourceType.GenericFile)]
    public void TipoDeArchivo_SeDeduceDeLaExtension(string path, ResourceType expected)
    {
        var resource = ResourceFactory.FromPath(path, isDirectory: false);

        Assert.Equal(expected, resource.ResourceType);
        Assert.Equal(path, resource.Path, ignoreCase: true);
    }

    [Fact]
    public void Carpeta_SeClasificaComoCarpeta()
    {
        var resource = ResourceFactory.FromPath(@"C:\proyectos\bim", isDirectory: true);

        Assert.Equal(ResourceType.Folder, resource.ResourceType);
    }

    [Fact]
    public void CarpetaConProyectoDeCodigo_SeMarcaComoProyecto()
    {
        var resource = ResourceFactory.FromPath(@"C:\dev\cmproyectosdesk", isDirectory: true, looksLikeCodeProject: true);

        Assert.Equal(ResourceType.VsCodeProject, resource.ResourceType);
    }

    [Theory]
    [InlineData("CMPROYECTOSDESK.sln", true)]
    [InlineData("package.json", true)]
    [InlineData("app.csproj", true)]
    [InlineData("notas.txt", false)]
    public void DeteccionDeProyecto_MiraLosArchivosDeLaCarpeta(string fileName, bool expected)
    {
        Assert.Equal(expected, ResourceFactory.LooksLikeCodeProject([fileName, "leeme.md"]));
    }

    [Fact]
    public void Ejecutable_RecibeDirectorioDeTrabajoPropio()
    {
        var resource = ResourceFactory.FromPath(@"C:\Programas\App\app.exe", isDirectory: false);

        Assert.Equal(@"C:\Programas\App\app.exe", resource.ExecutablePath);
        Assert.Equal(@"C:\Programas\App", resource.WorkingDirectory);
    }

    [Fact]
    public void PaginaWeb_GuardaNavegadorYPerfil()
    {
        var resource = ResourceFactory.FromUrl("ejemplo.com/ruta", "chrome", "Profile 2");

        Assert.Equal(ResourceType.WebPage, resource.ResourceType);

        // Sin esquema, el shell trataría la dirección como un archivo inexistente.
        Assert.Equal("https://ejemplo.com/ruta", resource.Url);
        Assert.Equal("chrome", resource.PreferredApplication);
        Assert.Equal("Profile 2", resource.BrowserProfile);
    }

    [Theory]
    [InlineData(@"C:\docs\informe.docx", "informe.docx")]
    [InlineData(@"C:\proyectos\bim\", "bim")]
    public void NombreSugerido_EsElNombreDelArchivoOCarpeta(string path, string expected)
    {
        var resource = ResourceFactory.FromPath(path, isDirectory: path.EndsWith('\\'));

        Assert.Equal(expected, ResourceFactory.SuggestName(resource));
    }

    [Fact]
    public void NombreSugerido_DeUnaUrlEsElDominio()
    {
        var resource = ResourceFactory.FromUrl("https://www.mef.gob.pe/normas/iso");

        Assert.Equal("www.mef.gob.pe", ResourceFactory.SuggestName(resource));
    }
}
