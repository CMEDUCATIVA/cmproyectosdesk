using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// El kanban como tarjeta: las tres columnas viven dentro de un marco propio, al final del
/// panel.
///
/// Antes eran tres ramas sueltas entre las carpetas del usuario. Envolverlas cambia dos
/// reglas —dónde viven y quién puede entrar— y esas son las que se fijan aquí.
/// </summary>
public class KanbanTests
{
    private static readonly Guid Kanban = Guid.NewGuid();
    private static readonly Guid Nuevo = Guid.NewGuid();
    private static readonly Guid Completado = Guid.NewGuid();
    private static readonly Guid Carpeta = Guid.NewGuid();
    private static readonly Guid Documento = Guid.NewGuid();

    private static TreeSnapshot Arbol() => new(new[]
    {
        new WorkspaceNode { Id = Carpeta, CustomName = "DESARROLLO", SortOrder = 100 },
        new WorkspaceNode
        {
            Id = Documento,
            ParentId = Carpeta,
            NodeType = NodeType.Resource,
            CustomName = "Informe",
            SortOrder = 100,
        },
        new WorkspaceNode
        {
            Id = Kanban,
            CustomName = "KANBAN",
            SortOrder = 1_000_000,
            Role = NodeRole.BoardGroup,
        },
        new WorkspaceNode
        {
            Id = Nuevo,
            ParentId = Kanban,
            CustomName = "Nuevo",
            SortOrder = 100,
            Role = NodeRole.BoardColumn,
        },
        new WorkspaceNode
        {
            Id = Completado,
            ParentId = Kanban,
            CustomName = "Completado",
            SortOrder = 300,
            Role = NodeRole.BoardColumn,
        },
    });

    [Fact]
    public void La_tarjeta_va_siempre_al_final()
    {
        // Es el sitio que pidió el usuario, y tiene su motivo: el tablero crece según le vas
        // soltando cosas, y en medio del panel empujaría las carpetas hacia abajo.
        var arbol = Arbol();

        Assert.Equal(Kanban, arbol.Roots[^1].Id);
    }

    [Fact]
    public void La_tarjeta_vuelve_al_final_aunque_su_orden_guardado_diga_otra_cosa()
    {
        var arbol = new TreeSnapshot(new[]
        {
            new WorkspaceNode
            {
                Id = Kanban,
                CustomName = "KANBAN",
                SortOrder = -900,           // se coló arriba del todo
                Role = NodeRole.BoardGroup,
            },
            new WorkspaceNode { Id = Carpeta, CustomName = "DESARROLLO", SortOrder = 100 },
        });

        Assert.Equal(Kanban, arbol.Roots[^1].Id);
    }

    [Fact]
    public void La_tarjeta_no_se_arrastra()
    {
        Assert.False(TreeOperations.PlanMove(Arbol(), Kanban, null, 0).IsValid);
        Assert.False(TreeOperations.PlanMove(Arbol(), Kanban, Carpeta, 0).IsValid);
    }

    [Fact]
    public void Dentro_de_la_tarjeta_solo_caben_sus_columnas()
    {
        // Soltar un archivo entre las columnas dejaría un elemento que no pertenece a
        // ninguna: ni nuevo, ni en proceso, ni completado.
        var plan = TreeOperations.PlanMove(Arbol(), Documento, Kanban, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("solo van sus columnas", plan.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Una_carpeta_del_usuario_tampoco_entra()
    {
        Assert.False(TreeOperations.PlanMove(Arbol(), Carpeta, Kanban, 0).IsValid);
    }

    [Fact]
    public void Las_columnas_se_reordenan_dentro_de_la_tarjeta()
    {
        // Que «Completado» pueda ir primero es lo que hace que el tablero sea del usuario.
        var plan = TreeOperations.PlanMove(Arbol(), Completado, Kanban, 0);

        Assert.True(plan.IsValid);
        Assert.Equal(Kanban, plan.Placements.Single(p => p.Id == Completado).ParentId);
    }

    [Fact]
    public void Una_columna_no_puede_salirse_de_la_tarjeta()
    {
        var plan = TreeOperations.PlanMove(Arbol(), Nuevo, null, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("dentro del kanban", plan.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Un_recurso_sigue_entrando_en_una_columna()
    {
        // El gesto central del tablero no cambia: arrastrar algo a «Nuevo».
        var plan = TreeOperations.PlanMove(Arbol(), Documento, Nuevo, 0);

        Assert.True(plan.IsValid);
        Assert.Equal(Nuevo, plan.Placements.Single(p => p.Id == Documento).ParentId);
    }
}
