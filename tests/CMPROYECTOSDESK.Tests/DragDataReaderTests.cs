using System.IO;
using System.Text;
using System.Windows;
using CMPROYECTOSDESK.App.Views.DragDrop;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Lectura de lo que sueltan los navegadores (§14).
///
/// Cada navegador entrega la dirección en un formato distinto, y esa diferencia es la que
/// hacía que arrastrar una pestaña no diera resultado. Estas pruebas fijan los tres
/// formatos que hay que entender.
/// </summary>
public class DragDataReaderTests
{
    private static DataObject WithStream(string format, string content, Encoding encoding)
    {
        var data = new DataObject();
        data.SetData(format, new MemoryStream(encoding.GetBytes(content)));
        return data;
    }

    [Fact]
    public void FormatoDeFirefox_DevuelveDireccionYTitulo()
    {
        // Firefox manda la URL y el título separados por un salto de línea.
        var data = WithStream(
            "text/x-moz-url",
            "https://www.youtube.com/\nYouTube",
            Encoding.Unicode);

        var result = DragDataReader.ReadUrl(data);

        Assert.NotNull(result);
        Assert.Equal("https://www.youtube.com/", result!.Value.Url);
        Assert.Equal("YouTube", result.Value.Title);
    }

    [Fact]
    public void FormatoDeChromiumEnUnicode_DevuelveLaDireccion()
    {
        // Chrome, Edge y Brave usan este formato, con la cadena terminada en cero.
        var data = WithStream(
            "UniformResourceLocatorW",
            "https://www.youtube.com/\0",
            Encoding.Unicode);

        var result = DragDataReader.ReadUrl(data);

        Assert.NotNull(result);
        Assert.Equal("https://www.youtube.com/", result!.Value.Url);
    }

    [Fact]
    public void FormatoAntiguoEnAnsi_TambienSeEntiende()
    {
        var data = WithStream("UniformResourceLocator", "https://ejemplo.com/pagina\0", Encoding.Default);

        var result = DragDataReader.ReadUrl(data);

        Assert.NotNull(result);
        Assert.Equal("https://ejemplo.com/pagina", result!.Value.Url);
    }

    [Fact]
    public void TextoPlanoConUnaDireccion_SeAcepta()
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, "  https://www.mef.gob.pe/  ");

        var result = DragDataReader.ReadUrl(data);

        Assert.NotNull(result);
        Assert.Equal("https://www.mef.gob.pe/", result!.Value.Url);
    }

    [Theory]
    [InlineData("esto no es una direccion")]
    [InlineData("ftp://servidor/archivo")]
    [InlineData("file:///C:/docs/informe.docx")]
    [InlineData("")]
    public void TextoQueNoEsUnaPaginaWeb_SeRechaza(string text)
    {
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, text);

        Assert.Null(DragDataReader.ReadUrl(data));
    }

    [Fact]
    public void ArchivosSoltados_SeLeenComoRutas()
    {
        var data = new DataObject();
        data.SetData(DataFormats.FileDrop, new[] { @"C:\docs\informe.docx", @"C:\docs\matriz.xlsx" });

        var paths = DragDataReader.ReadPaths(data);

        Assert.Equal(2, paths.Count);
        Assert.Contains(@"C:\docs\informe.docx", paths);
    }

    [Fact]
    public void ContenidoAprovechable_SeDetectaEnAmbosCasos()
    {
        var conArchivos = new DataObject();
        conArchivos.SetData(DataFormats.FileDrop, new[] { @"C:\docs\informe.docx" });

        var conUrl = WithStream("UniformResourceLocatorW", "https://ejemplo.com\0", Encoding.Unicode);

        var vacio = new DataObject();
        vacio.SetData(DataFormats.UnicodeText, "hola");

        Assert.True(DragDataReader.HasDroppableContent(conArchivos));
        Assert.True(DragDataReader.HasDroppableContent(conUrl));
        Assert.False(DragDataReader.HasDroppableContent(vacio));
        Assert.False(DragDataReader.HasDroppableContent(null));
    }
}
