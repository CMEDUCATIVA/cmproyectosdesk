using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Comprobaciones de los valores por defecto del dominio. Son baratas y sirven de red:
/// si alguien cambia un valor por defecto sin querer, salta aquí y no en producción.
/// </summary>
public class DomainDefaultsTests
{
    [Fact]
    public void NodoNuevo_EsRamaRaizExpandible()
    {
        var node = new WorkspaceNode();

        Assert.NotEqual(Guid.Empty, node.Id);
        Assert.Null(node.ParentId);
        Assert.Equal(NodeType.Branch, node.NodeType);
        Assert.True(node.IsBranch);
        Assert.False(node.IsExpanded);
    }

    [Theory]
    [InlineData(NodeType.Branch, true)]
    [InlineData(NodeType.Session, true)]
    [InlineData(NodeType.Group, true)]
    [InlineData(NodeType.Resource, false)]
    [InlineData(NodeType.Separator, false)]
    public void IsBranch_DistingueRamasDeHojas(NodeType tipo, bool esperado)
    {
        var node = new WorkspaceNode { NodeType = tipo };

        Assert.Equal(esperado, node.IsBranch);
    }

    [Fact]
    public void AjustesPorDefecto_NoFuerzanCierresNiOcupanElBordeEntero()
    {
        var settings = new ApplicationSettings();

        // §20: el cierre forzado nunca viene activado de fábrica.
        Assert.False(settings.AllowForceClose);

        // §17: la zona sensible debe quedarse en el rango razonable de 2 a 10 píxeles.
        Assert.InRange(settings.HotZoneWidth, 2, 10);

        Assert.Equal(PanelEdge.Left, settings.Edge);
        Assert.Equal(PanelMode.Auto, settings.Mode);
        Assert.Equal(OpenBehavior.BringToFront, settings.DefaultOpenBehavior);
    }

    [Fact]
    public void RectanguloDeVentana_CalculaAnchoYAlto()
    {
        var rect = new WindowRect(100, 50, 400, 350);

        Assert.Equal(300, rect.Width);
        Assert.Equal(300, rect.Height);
    }
}
