using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>Buscador del panel (§18).</summary>
public class NodeSearchTests
{
    private static TreeSnapshot BuildTree()
    {
        var bim = Guid.NewGuid();
        var oir = Guid.NewGuid();

        return new TreeSnapshot(new[]
        {
            new WorkspaceNode { Id = bim, CustomName = "IMPLEMENTACIÓN BIM", SortOrder = 100 },
            new WorkspaceNode { Id = oir, ParentId = bim, CustomName = "OIR", SortOrder = 100 },
            new WorkspaceNode
            {
                Id = Guid.NewGuid(),
                ParentId = oir,
                CustomName = "Investigación ISO 19650 para clase",
                NodeType = NodeType.Resource,
                SortOrder = 100,
                OriginalName = "NTP ISO 19650-1.pdf - Google Chrome",
                Resource = new WorkspaceResource
                {
                    ResourceType = ResourceType.WebPage,
                    Url = "https://www.mef.gob.pe/normas/iso-19650",
                },
            },
            new WorkspaceNode
            {
                Id = Guid.NewGuid(),
                ParentId = oir,
                CustomName = "Matriz de responsabilidades",
                NodeType = NodeType.Resource,
                SortOrder = 200,
                Resource = new WorkspaceResource
                {
                    ResourceType = ResourceType.ExcelWorkbook,
                    Path = @"D:\proyectos\bim\matriz.xlsx",
                },
            },
        });
    }

    [Theory]
    [InlineData("implementacion")]   // sin tilde
    [InlineData("IMPLEMENTACIÓN")]   // con tilde y en mayúsculas
    [InlineData("bim")]
    public void BusquedaSinTildes_EncuentraLoAcentuado(string query)
    {
        var results = NodeSearch.Search(BuildTree(), query);

        Assert.Contains(results, n => n.CustomName == "IMPLEMENTACIÓN BIM");
    }

    [Fact]
    public void SeBuscaTambienEnLaRuta()
    {
        var results = NodeSearch.Search(BuildTree(), "matriz.xlsx");

        Assert.Single(results);
        Assert.Equal("Matriz de responsabilidades", results[0].CustomName);
    }

    [Fact]
    public void SeBuscaTambienEnLaDireccionWeb()
    {
        var results = NodeSearch.Search(BuildTree(), "mef.gob.pe");

        Assert.Single(results);
        Assert.Contains("ISO 19650", results[0].CustomName);
    }

    [Fact]
    public void SeBuscaEnElTituloOriginalAunqueSeHayaRenombrado()
    {
        // El nombre personalizado ya no dice «Chrome», pero el título original sí (§7, §18).
        var results = NodeSearch.Search(BuildTree(), "chrome");

        Assert.Single(results);
    }

    [Fact]
    public void VariasPalabras_DebenAparecerTodas_AunqueEnCamposDistintos()
    {
        var tree = BuildTree();

        // «iso» está en el nombre y «mef» en la dirección: el mismo nodo satisface ambas.
        Assert.Single(NodeSearch.Search(tree, "iso mef"));

        // «iso» existe, «revit» no: no debe devolver nada.
        Assert.Empty(NodeSearch.Search(tree, "iso revit"));
    }

    [Fact]
    public void LoQueEmpiezaPorLoEscrito_SaleAntes()
    {
        var tree = BuildTree();

        var results = NodeSearch.Search(tree, "matriz");

        // «Matriz de responsabilidades» empieza por el término, así que va primero.
        Assert.Equal("Matriz de responsabilidades", results[0].CustomName);
    }

    [Fact]
    public void BusquedaVacia_NoDevuelveNada()
    {
        var tree = BuildTree();

        Assert.Empty(NodeSearch.Search(tree, string.Empty));
        Assert.Empty(NodeSearch.Search(tree, "   "));
    }

    [Fact]
    public void RutaJerarquica_SeConstruyeDeRaizAHoja()
    {
        var tree = BuildTree();
        var node = tree.All.Single(n => n.CustomName.StartsWith("Investigación", StringComparison.Ordinal));

        // §18 pide exactamente esto: «Implementación BIM > DIVINFRA > OIR».
        Assert.Equal("IMPLEMENTACIÓN BIM › OIR", NodeSearch.BuildBreadcrumb(tree, node));
    }

    [Fact]
    public void RutaJerarquica_DeUnaRaiz_EstaVacia()
    {
        var tree = BuildTree();
        var raiz = tree.Roots[0];

        Assert.Equal(string.Empty, NodeSearch.BuildBreadcrumb(tree, raiz));
    }
}
