using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Alta de una ventana abierta como recurso.
///
/// Importa sobre todo el nombre propuesto: es lo que el usuario verá en el panel, y un
/// título en bruto arrastra la marca del programa detrás («Informe — Word»), que como
/// etiqueta sobra.
/// </summary>
public class WindowResourceTests
{
    private static WindowReference Window(string title, string process = "WINWORD") =>
        new()
        {
            Handle = 1234,
            Title = title,
            ClassName = "OpusApp",
            ProcessId = 42,
            ProcessName = process,
            ExecutablePath = @"C:\Program Files\Microsoft Office\WINWORD.EXE",
        };

    [Theory]
    [InlineData("Informe.docx - Word", "Informe.docx")]
    [InlineData("Informe.docx — Word", "Informe.docx")]
    [InlineData("Informe.docx – Word", "Informe.docx")]
    [InlineData("Informe.docx | Word", "Informe.docx")]
    public void Se_quita_el_nombre_del_programa(string title, string expected)
    {
        Assert.Equal(expected, ResourceFactory.SuggestWindowName(Window(title)));
    }

    [Fact]
    public void Se_corta_por_el_ultimo_separador()
    {
        // Los nombres de archivo llevan guiones con frecuencia. Cortar por el primero
        // dejaría «2026» en vez del documento entero.
        Assert.Equal(
            "2026 - Presupuesto - final.docx",
            ResourceFactory.SuggestWindowName(Window("2026 - Presupuesto - final.docx - Word")));
    }

    [Fact]
    public void Si_el_separador_no_precede_al_programa_no_se_corta()
    {
        Assert.Equal(
            "Notas - borrador",
            ResourceFactory.SuggestWindowName(Window("Notas - borrador", "notepad")));
    }

    [Theory]
    [InlineData("Página - Google Chrome", "chrome", "Página")]
    [InlineData("archivo.cs - proyecto - Visual Studio Code", "Code", "archivo.cs - proyecto")]
    [InlineData("Libro1 - Excel", "EXCEL", "Libro1")]
    public void La_marca_y_el_ejecutable_no_tienen_por_que_coincidir(
        string title, string process, string expected)
    {
        // «Google Chrome» contiene al proceso; «Word» está contenido en «WINWORD». Hay que
        // reconocer los dos sentidos o media suite de Office se queda con la marca pegada.
        Assert.Equal(expected, ResourceFactory.SuggestWindowName(Window(title, process)));
    }

    [Fact]
    public void Un_titulo_que_es_solo_el_programa_se_conserva()
    {
        // Cortar aquí dejaría la fila sin nombre, que en el panel es una fila invisible.
        Assert.Equal("Word", ResourceFactory.SuggestWindowName(Window("Word")));
    }

    [Fact]
    public void Sin_titulo_se_usa_el_nombre_del_programa()
    {
        Assert.Equal("Code", ResourceFactory.SuggestWindowName(Window("   ", "Code")));
    }

    [Fact]
    public void El_recurso_guarda_el_ejecutable_y_no_solo_el_identificador()
    {
        // El identificador de ventana muere al cerrar el programa; el ejecutable es lo que
        // permite volver a abrirlo mañana.
        var resource = ResourceFactory.FromWindow(Window("Informe.docx - Word"));

        Assert.Equal(ResourceType.OpenWindow, resource.ResourceType);
        Assert.Equal(@"C:\Program Files\Microsoft Office\WINWORD.EXE", resource.ExecutablePath);
        Assert.Equal(1234, resource.LastKnownWindowHandle);
        Assert.Equal(42, resource.LastKnownProcessId);
        Assert.Equal("WINWORD", resource.LastKnownProcessName);
        Assert.Equal("Informe.docx - Word", resource.LastKnownWindowTitle);
    }
}
