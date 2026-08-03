using CMPROYECTOSDESK.Application;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Pruebas de la colocación del panel (§29: escalado al 100 %, 125 %, 150 % y 200 %, y
/// comportamiento con varios monitores).
/// </summary>
public class PanelGeometryTests
{
    /// <summary>Monitor principal a la izquierda del escritorio virtual, con barra de tareas abajo.</summary>
    private static MonitorInfo Primary(double scale = 1.0) => new()
    {
        DeviceName = @"\\.\DISPLAY2",
        Bounds = new WindowRect(0, 0, 1920, 1080),
        WorkArea = new WindowRect(0, 0, 1920, 1040),
        IsPrimary = true,
        DpiScale = scale,
    };

    /// <summary>Segundo monitor a la derecha: su borde izquierdo no es un borde de pantalla.</summary>
    private static MonitorInfo Secondary(double scale = 1.0) => new()
    {
        DeviceName = @"\\.\DISPLAY1",
        Bounds = new WindowRect(1920, 0, 3840, 1080),
        WorkArea = new WindowRect(1920, 0, 3840, 1080),
        IsPrimary = false,
        DpiScale = scale,
    };

    [Theory]
    [InlineData(1.00, 320)]
    [InlineData(1.25, 400)]
    [InlineData(1.50, 480)]
    [InlineData(2.00, 640)]
    public void AnchoDelPanel_SeConvierteConLaEscalaDelMonitor(double scale, int expectedPx)
    {
        var bounds = PanelGeometry.CalculatePanelBounds(Primary(scale), PanelEdge.Left, 320);

        Assert.Equal(expectedPx, bounds.Width);
    }

    [Fact]
    public void PanelIzquierdo_SeApoyaEnElAreaDeTrabajo_NoTapaLaBarraDeTareas()
    {
        var monitor = Primary();

        var bounds = PanelGeometry.CalculatePanelBounds(monitor, PanelEdge.Left, 320);

        Assert.Equal(0, bounds.Left);
        Assert.Equal(320, bounds.Right);
        Assert.Equal(monitor.WorkArea.Top, bounds.Top);
        Assert.Equal(monitor.WorkArea.Bottom, bounds.Bottom);
        Assert.True(bounds.Bottom < monitor.Bounds.Bottom, "El panel no debe llegar hasta el borde físico.");
    }

    [Fact]
    public void PanelDerecho_SeAlineaConElBordeDerecho()
    {
        var bounds = PanelGeometry.CalculatePanelBounds(Primary(), PanelEdge.Right, 320);

        Assert.Equal(1600, bounds.Left);
        Assert.Equal(1920, bounds.Right);
    }

    [Fact]
    public void PanelEnElSegundoMonitor_UsaSusPropiasCoordenadas()
    {
        var bounds = PanelGeometry.CalculatePanelBounds(Secondary(), PanelEdge.Left, 320);

        // Sin esto, el panel del monitor derecho aparecería sobre el monitor izquierdo.
        Assert.Equal(1920, bounds.Left);
        Assert.Equal(2240, bounds.Right);
    }

    [Fact]
    public void AnchoDelPanel_SeMantieneDentroDeLosLimitesRazonables()
    {
        var estrecho = PanelGeometry.CalculatePanelBounds(Primary(), PanelEdge.Left, 10);
        var enorme = PanelGeometry.CalculatePanelBounds(Primary(), PanelEdge.Left, 5000);

        Assert.Equal((int)PanelGeometry.MinimumWidth, estrecho.Width);
        Assert.Equal((int)PanelGeometry.MaximumWidth, enorme.Width);
    }

    [Fact]
    public void ZonaSensible_CubreElAltoCompletoDelMonitor_IncluidaLaBarraDeTareas()
    {
        var monitor = Primary();

        var zone = PanelGeometry.CalculateHotZone(monitor, PanelEdge.Left, 4);

        Assert.Equal(0, zone.Left);
        Assert.Equal(4, zone.Right);
        Assert.Equal(monitor.Bounds.Top, zone.Top);
        Assert.Equal(monitor.Bounds.Bottom, zone.Bottom);
    }

    [Fact]
    public void ZonaSensible_DelSegundoMonitor_NoSeSolapaConElPrimero()
    {
        var zone = PanelGeometry.CalculateHotZone(Secondary(), PanelEdge.Left, 4);

        Assert.Equal(1920, zone.Left);
        Assert.Equal(1924, zone.Right);

        // Un cursor en el borde real de la pantalla izquierda no debe activar este panel.
        Assert.False(PanelGeometry.Contains(zone, new ScreenPoint(1, 500)));
        Assert.True(PanelGeometry.Contains(zone, new ScreenPoint(1921, 500)));
    }

    [Theory]
    [InlineData(0, 500, true)]
    [InlineData(3, 500, true)]
    [InlineData(4, 500, false)]
    [InlineData(-1, 500, false)]
    [InlineData(2, 1080, false)]
    public void Contains_ExcluyeLosBordesDerechoEInferior(int x, int y, bool expected)
    {
        var zone = PanelGeometry.CalculateHotZone(Primary(), PanelEdge.Left, 4);

        Assert.Equal(expected, PanelGeometry.Contains(zone, new ScreenPoint(x, y)));
    }

    [Theory]
    [InlineData(PanelEdge.Left, -320)]
    [InlineData(PanelEdge.Right, 320)]
    public void DesplazamientoOculto_SacaElPanelPorSuPropioBorde(PanelEdge edge, double expected)
    {
        Assert.Equal(expected, PanelGeometry.HiddenOffset(edge, 320));
    }
}
