using CMPROYECTOSDESK.Application.Services;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Comparación de rutas y direcciones (§13). Es la base de «no abrir duplicados»: si estas
/// reglas fallan, CMPROYECTOSDESK abre dos veces lo mismo o se niega a abrir algo distinto.
/// </summary>
public class NormalizerTests
{
    [Theory]
    [InlineData(@"C:\docs\informe.docx", @"c:\DOCS\Informe.docx")]
    [InlineData(@"C:\docs\informe.docx", @"C:\docs\..\docs\informe.docx")]
    [InlineData(@"C:\docs\", @"C:\docs")]
    [InlineData(@"  ""C:\docs\informe.docx""  ", @"C:\docs\informe.docx")]
    public void RutasEquivalentes_SeReconocenComoLaMisma(string left, string right)
    {
        Assert.True(PathNormalizer.AreSame(left, right));
    }

    [Theory]
    [InlineData(@"C:\docs\informe.docx", @"C:\docs\informe2.docx")]
    [InlineData(@"C:\docs\informe.docx", null)]
    [InlineData(null, null)]
    public void RutasDistintas_NoSeConfunden(string? left, string? right)
    {
        Assert.False(PathNormalizer.AreSame(left, right));
    }

    [Fact]
    public void RutaDentroDeOtra_SeDetecta()
    {
        Assert.True(PathNormalizer.IsInside(@"C:\proyectos", @"C:\proyectos\bim\modelo.rvt"));
        Assert.False(PathNormalizer.IsInside(@"C:\proyectos", @"C:\proyectos2\modelo.rvt"));

        // Una carpeta no está dentro de sí misma.
        Assert.False(PathNormalizer.IsInside(@"C:\proyectos", @"C:\proyectos"));
    }

    [Theory]
    [InlineData("ejemplo.com", "https://ejemplo.com")]
    [InlineData("http://ejemplo.com", "http://ejemplo.com")]
    [InlineData("  https://ejemplo.com  ", "https://ejemplo.com")]
    public void UrlSinEsquema_RecibeHttps(string input, string expected)
    {
        Assert.Equal(expected, UrlNormalizer.Normalize(input));
    }

    [Theory]
    [InlineData("https://ejemplo.com/ruta", "https://www.ejemplo.com/ruta")]
    [InlineData("https://ejemplo.com/ruta", "https://EJEMPLO.com/RUTA/")]
    [InlineData("https://ejemplo.com/p?a=1", "https://ejemplo.com/p?a=1&utm_source=correo")]
    [InlineData("https://ejemplo.com/p#seccion", "https://ejemplo.com/p#otra")]
    [InlineData("https://ejemplo.com/p?a=1&b=2", "https://ejemplo.com/p?b=2&a=1")]
    public void DireccionesEquivalentes_SeReconocenComoLaMisma(string left, string right)
    {
        Assert.True(UrlNormalizer.AreSame(left, right));
    }

    [Theory]
    [InlineData("https://ejemplo.com/uno", "https://ejemplo.com/dos")]
    [InlineData("https://ejemplo.com", "https://otro.com")]
    [InlineData("http://ejemplo.com", "https://ejemplo.com")]
    [InlineData("https://ejemplo.com/p?id=1", "https://ejemplo.com/p?id=2")]
    public void DireccionesDistintas_NoSeConfunden(string left, string right)
    {
        Assert.False(UrlNormalizer.AreSame(left, right));
    }
}
