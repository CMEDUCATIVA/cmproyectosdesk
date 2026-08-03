using CMPROYECTOSDESK.WindowsIntegration;
using CMPROYECTOSDESK.WindowsIntegration.Native;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>Interpretación de la combinación del atajo global (§17).</summary>
public class HotkeyParsingTests
{
    [Fact]
    public void AtajoPorDefecto_SeInterpretaComoControlMasAltMasEspacio()
    {
        var ok = GlobalHotkeyService.TryParseGesture("Ctrl+Alt+Space", out var modifiers, out var key);

        Assert.True(ok);
        Assert.True(modifiers.HasFlag(HotkeyModifiers.Control));
        Assert.True(modifiers.HasFlag(HotkeyModifiers.Alt));
        Assert.False(modifiers.HasFlag(HotkeyModifiers.Shift));
        Assert.Equal(0x20u, key); // VK_SPACE
    }

    [Theory]
    [InlineData("Win+Shift+V")]
    [InlineData("control+alt+v")]
    [InlineData("  Ctrl + Alt + F12  ")]
    public void SeAdmitenVariantesDeEscritura(string gesture)
    {
        Assert.True(GlobalHotkeyService.TryParseGesture(gesture, out _, out var key));
        Assert.NotEqual(0u, key);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Ctrl")]                 // sin tecla final
    [InlineData("Space")]                // sin modificadores: secuestraría la barra espaciadora
    [InlineData("Ctrl+Alt+NoExiste")]    // tecla desconocida
    [InlineData("Ctrl+Space+Alt")]       // la tecla no va la última
    public void CombinacionesInvalidas_SeRechazanSinExcepcion(string gesture)
    {
        Assert.False(GlobalHotkeyService.TryParseGesture(gesture, out _, out _));
    }
}
