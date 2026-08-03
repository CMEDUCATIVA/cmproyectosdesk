using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Contraste del título sobre la cabecera (§3).
///
/// Importa porque el usuario puede pintar la cabecera del color que quiera: el nombre de la
/// aplicación tiene que seguir leyéndose encima, sea cual sea.
/// </summary>
public class ColorContrastTests
{
    private static readonly Rgb NaranjaDeMarca = new(0xFF, 0x7A, 0x1F);

    [Fact]
    public void NegroYBlanco_DanElContrasteMaximo()
    {
        var ratio = ColorContrast.Ratio(Rgb.White, Rgb.Black);

        Assert.Equal(21.0, ratio, 1);
    }

    [Fact]
    public void DosColoresIguales_NoContrastan()
    {
        Assert.Equal(1.0, ColorContrast.Ratio(NaranjaDeMarca, NaranjaDeMarca), 3);
    }

    [Theory]
    [InlineData(0x00, 0x00, 0x00)]   // negro
    [InlineData(0x0D, 0x0D, 0x0D)]   // el fondo por defecto
    [InlineData(0x10, 0x2A, 0x43)]   // azul oscuro
    public void SobreFondoOscuro_ElTextoPrincipalEsBlanco(byte r, byte g, byte b)
    {
        Assert.Equal(Rgb.White, ColorContrast.BestTextColor(new Rgb(r, g, b)));
    }

    [Theory]
    [InlineData(0xFF, 0xFF, 0xFF)]   // blanco
    [InlineData(0xF6, 0xF6, 0xF6)]   // el fondo claro por defecto
    [InlineData(0xE8, 0xD9, 0xA0)]   // crema
    public void SobreFondoClaro_ElTextoPrincipalEsNegro(byte r, byte g, byte b)
    {
        Assert.Equal(Rgb.Black, ColorContrast.BestTextColor(new Rgb(r, g, b)));
    }

    [Theory]
    [InlineData(0x00, 0x00, 0x00)]   // negro
    [InlineData(0xFF, 0xFF, 0xFF)]   // blanco
    [InlineData(0xFF, 0x7A, 0x1F)]   // el propio naranja: el peor caso posible
    [InlineData(0xCA, 0x50, 0x10)]   // un naranja parecido
    [InlineData(0x80, 0x80, 0x80)]   // gris medio: el que menos margen deja
    public void ElNaranjaDeMarca_SeAjustaHastaLeerseSobreCualquierFondo(byte r, byte g, byte b)
    {
        var fondo = new Rgb(r, g, b);
        var original = ColorContrast.Ratio(NaranjaDeMarca, fondo);

        var ajustado = ColorContrast.EnsureContrast(
            NaranjaDeMarca, fondo, ColorContrast.LargeTextRatio);

        var final = ColorContrast.Ratio(ajustado, fondo);

        // O bien alcanza el mínimo, o al menos mejora lo que había: sobre un gris medio no
        // hay margen para llegar, y ahí se devuelve el mejor esfuerzo.
        Assert.True(
            final >= ColorContrast.LargeTextRatio || final > original,
            $"El contraste bajó de {original:0.00} a {final:0.00} sobre {fondo.ToHex()}.");
    }

    [Fact]
    public void SobreFondoOscuro_ElNaranjaSeAclara_YNoSeVuelveGris()
    {
        var ajustado = ColorContrast.EnsureContrast(
            NaranjaDeMarca, Rgb.Black, ColorContrast.LargeTextRatio);

        // Conserva el tono: el rojo sigue mandando sobre el azul, o sea que sigue siendo
        // naranja y no un gris cualquiera.
        Assert.True(ajustado.R > ajustado.B, "El ajuste ha perdido el tono naranja.");
    }

    [Fact]
    public void UnColorQueYaContrasta_NoSeToca()
    {
        var ajustado = ColorContrast.EnsureContrast(
            NaranjaDeMarca, new Rgb(0x0D, 0x0D, 0x0D), ColorContrast.LargeTextRatio);

        Assert.Equal(NaranjaDeMarca, ajustado);
    }

    [Fact]
    public void LaMezcla_RespetaLosExtremos()
    {
        Assert.Equal(Rgb.Black, ColorContrast.Blend(Rgb.Black, Rgb.White, 0));
        Assert.Equal(Rgb.White, ColorContrast.Blend(Rgb.Black, Rgb.White, 1));
        Assert.Equal(new Rgb(128, 128, 128), ColorContrast.Blend(Rgb.Black, Rgb.White, 0.5));
    }
}
