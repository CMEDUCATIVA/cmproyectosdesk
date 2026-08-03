using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Reglas del árbol y del drag &amp; drop (§29: creación de ramas y subramas, profundidad
/// ilimitada, ordenamiento, prevención de ciclos).
/// </summary>
public class TreeOperationsTests
{
    private static WorkspaceNode Node(string name, Guid id, Guid? parentId, int order, NodeType type = NodeType.Branch) =>
        new()
        {
            Id = id,
            ParentId = parentId,
            CustomName = name,
            SortOrder = order,
            NodeType = type,
        };

    /// <summary>Estructura de ejemplo tomada del §5: cinco niveles encadenados.</summary>
    private static (TreeSnapshot Tree, Guid Bim, Guid Divinfra, Guid Requisitos, Guid Oir, Guid Investigacion)
        BuildDeepTree()
    {
        var bim = Guid.NewGuid();
        var divinfra = Guid.NewGuid();
        var requisitos = Guid.NewGuid();
        var oir = Guid.NewGuid();
        var investigacion = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("IMPLEMENTACION BIM", bim, null, 100),
            Node("DIVINFRA", divinfra, bim, 100),
            Node("REQUISITOS DE INFORMACION", requisitos, divinfra, 100),
            Node("OIR", oir, requisitos, 100),
            Node("INVESTIGACION", investigacion, oir, 100),
        });

        return (tree, bim, divinfra, requisitos, oir, investigacion);
    }

    [Fact]
    public void Arbol_AdmiteProfundidadSinLimiteFijo()
    {
        var (tree, bim, _, _, _, investigacion) = BuildDeepTree();

        Assert.Equal(0, tree.DepthOf(bim));
        Assert.Equal(4, tree.DepthOf(investigacion));
        Assert.Equal(4, tree.AncestorsOf(investigacion).Count());
        Assert.Single(tree.Roots);
    }

    [Fact]
    public void Descendientes_RecorrenTodaLaRama()
    {
        var (tree, bim, _, _, _, _) = BuildDeepTree();

        Assert.Equal(4, tree.DescendantsOf(bim).Count());
    }

    [Fact]
    public void NodoHuerfano_SeTrataComoRaiz_EnLugarDePerderse()
    {
        var huerfano = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Rama perdida", huerfano, Guid.NewGuid(), 100),
        });

        Assert.Single(tree.Roots);
        Assert.Equal(huerfano, tree.Roots[0].Id);
    }

    [Fact]
    public void MoverRamaDentroDeSuPropioDescendiente_SeRechaza()
    {
        var (tree, bim, _, _, oir, _) = BuildDeepTree();

        var plan = TreeOperations.PlanMove(tree, bim, oir, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("descendientes", plan.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(plan.Placements);
    }

    [Fact]
    public void MoverRamaDentroDeSiMisma_SeRechaza()
    {
        var (tree, bim, _, _, _, _) = BuildDeepTree();

        var plan = TreeOperations.PlanMove(tree, bim, bim, 0);

        Assert.False(plan.IsValid);
    }

    [Fact]
    public void MoverDentroDeUnaHoja_SeRechaza()
    {
        var rama = Guid.NewGuid();
        var hoja = Guid.NewGuid();
        var otro = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Rama", rama, null, 100),
            Node("Documento", hoja, rama, 100, NodeType.Resource),
            Node("Otro", otro, rama, 200),
        });

        var plan = TreeOperations.PlanMove(tree, otro, hoja, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("ramas", plan.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MoverUnaRamaAOtra_ArrastraSusHijos()
    {
        var (tree, bim, divinfra, requisitos, _, _) = BuildDeepTree();

        // DIVINFRA sale de BIM y pasa a ser raíz; sus hijos no se tocan porque cuelgan de
        // ella, no del árbol: mover el padre basta para llevarse toda la rama.
        var plan = TreeOperations.PlanMove(tree, divinfra, null, 1);

        Assert.True(plan.IsValid);
        Assert.Contains(plan.Placements, p => p.Id == divinfra && p.ParentId is null);
        Assert.DoesNotContain(plan.Placements, p => p.Id == requisitos);
        Assert.DoesNotContain(plan.Placements, p => p.Id == bim && p.ParentId != null);
    }

    [Fact]
    public void Reordenar_DentroDeLaMismaRama_RenumeraConHuecos()
    {
        var raiz = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var c = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Raiz", raiz, null, 100),
            Node("A", a, raiz, 100),
            Node("B", b, raiz, 200),
            Node("C", c, raiz, 300),
        });

        // C se lleva al principio: el orden debe quedar C, A, B.
        var plan = TreeOperations.PlanMove(tree, c, raiz, 0);

        Assert.True(plan.IsValid);

        var byId = plan.Placements.ToDictionary(p => p.Id, p => p.SortOrder);
        Assert.Equal(TreeOperations.SortOrderGap, byId[c]);
        Assert.Equal(TreeOperations.SortOrderGap * 2, byId[a]);
        Assert.Equal(TreeOperations.SortOrderGap * 3, byId[b]);
    }

    [Fact]
    public void MoverALaMismaPosicion_NoGeneraEscrituras()
    {
        var raiz = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Raiz", raiz, null, 100),
            Node("A", a, raiz, 100),
            Node("B", b, raiz, 200),
        });

        var plan = TreeOperations.PlanMove(tree, a, raiz, 0);

        Assert.True(plan.IsValid);
        Assert.True(plan.IsNoOp);
    }

    [Fact]
    public void IndiceFueraDeRango_SeAjustaAlExtremo_SinFallar()
    {
        var raiz = Guid.NewGuid();
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Raiz", raiz, null, 100),
            Node("A", a, raiz, 100),
            Node("B", b, raiz, 200),
        });

        var alFinal = TreeOperations.PlanMove(tree, a, raiz, 99);
        var alPrincipio = TreeOperations.PlanMove(tree, a, raiz, -5);

        Assert.True(alFinal.IsValid);
        Assert.True(alPrincipio.IsValid);
        Assert.Equal(TreeOperations.SortOrderGap * 2, alFinal.Placements.Single(p => p.Id == a).SortOrder);
    }

    [Fact]
    public void SiguientePosicion_DejaHuecoParaAnadirAlFinal()
    {
        var raiz = Guid.NewGuid();

        var tree = new TreeSnapshot(new[]
        {
            Node("Raiz", raiz, null, 100),
            Node("A", Guid.NewGuid(), raiz, 100),
            Node("B", Guid.NewGuid(), raiz, 200),
        });

        Assert.Equal(300, TreeOperations.NextSortOrder(tree, raiz));
        Assert.Equal(200, TreeOperations.NextSortOrder(tree, null));
    }

    [Fact]
    public void NodoQueYaNoExiste_NoRompeElArrastre()
    {
        var (tree, _, _, _, _, _) = BuildDeepTree();

        var plan = TreeOperations.PlanMove(tree, Guid.NewGuid(), null, 0);

        Assert.False(plan.IsValid);
        Assert.NotNull(plan.Reason);
    }
}
