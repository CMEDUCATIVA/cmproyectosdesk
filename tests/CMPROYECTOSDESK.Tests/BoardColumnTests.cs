using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Reglas de las columnas fijas del tablero: Nuevo, En proceso y Completado.
///
/// Son ramas normales salvo por cuatro cosas: no se quitan, no cuelgan de nadie, no
/// admiten ramas dentro y se pueden reordenar entre ellas.
/// </summary>
public class BoardColumnTests
{
    private static readonly Guid Kanban = Guid.NewGuid();
    private static readonly Guid Nuevo = Guid.NewGuid();
    private static readonly Guid EnProceso = Guid.NewGuid();
    private static readonly Guid Completado = Guid.NewGuid();
    private static readonly Guid RamaNormal = Guid.NewGuid();
    private static readonly Guid Documento = Guid.NewGuid();

    // Las tres columnas cuelgan de la tarjeta del kanban, que es donde viven desde que el
    // tablero se dibuja envuelto.
    private static TreeSnapshot BuildBoard() => new(new[]
    {
        new WorkspaceNode { Id = Kanban, CustomName = "KANBAN", SortOrder = 1000, Role = NodeRole.BoardGroup },
        new WorkspaceNode { Id = Nuevo, ParentId = Kanban, CustomName = "Nuevo", SortOrder = 100, Role = NodeRole.BoardColumn },
        new WorkspaceNode { Id = EnProceso, ParentId = Kanban, CustomName = "En proceso", SortOrder = 200, Role = NodeRole.BoardColumn },
        new WorkspaceNode { Id = Completado, ParentId = Kanban, CustomName = "Completado", SortOrder = 300, Role = NodeRole.BoardColumn },
        new WorkspaceNode { Id = RamaNormal, CustomName = "Proyectos", SortOrder = 400 },
        new WorkspaceNode
        {
            Id = Documento,
            ParentId = Nuevo,
            CustomName = "Informe",
            NodeType = NodeType.Resource,
            SortOrder = 100,
        },
    });

    [Fact]
    public void UnaColumna_NoPuedeMeterseDentroDeOtraRama()
    {
        var plan = TreeOperations.PlanMove(BuildBoard(), Nuevo, RamaNormal, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("dentro del kanban", plan.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void UnaColumna_NoPuedeMeterseDentroDeOtraColumna()
    {
        var plan = TreeOperations.PlanMove(BuildBoard(), Nuevo, Completado, 0);

        Assert.False(plan.IsValid);
    }

    [Fact]
    public void LasColumnas_SiSePuedenReordenarEntreEllas()
    {
        // Es lo que hace que el tablero sea del usuario: Completado puede ir primero, pero
        // siempre dentro de la tarjeta.
        var plan = TreeOperations.PlanMove(BuildBoard(), Completado, Kanban, 0);

        Assert.True(plan.IsValid);
        Assert.Equal(TreeOperations.SortOrderGap, plan.Placements.Single(p => p.Id == Completado).SortOrder);
    }

    [Fact]
    public void EnUnaColumna_NoCabenRamas()
    {
        var plan = TreeOperations.PlanMove(BuildBoard(), RamaNormal, EnProceso, 0);

        Assert.False(plan.IsValid);
        Assert.Contains("solo caben recursos", plan.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EnUnaColumna_SiCabenRecursos()
    {
        // Mover el documento de «Nuevo» a «En proceso» es el gesto central de un tablero.
        var plan = TreeOperations.PlanMove(BuildBoard(), Documento, EnProceso, 0);

        Assert.True(plan.IsValid);
        Assert.Equal(EnProceso, plan.Placements.Single(p => p.Id == Documento).ParentId);
    }

    [Fact]
    public void UnRecurso_PuedeSalirDeLaColumnaAUnaRamaNormal()
    {
        var plan = TreeOperations.PlanMove(BuildBoard(), Documento, RamaNormal, 0);

        Assert.True(plan.IsValid);
    }

    [Fact]
    public void ElEntornoComun_TampocoPuedeAnidarse()
    {
        var entorno = Guid.NewGuid();

        var arbol = new TreeSnapshot(new[]
        {
            new WorkspaceNode
            {
                Id = entorno,
                CustomName = "Entorno común de datos",
                Role = NodeRole.EnvironmentRoot,
            },
            new WorkspaceNode { Id = RamaNormal, CustomName = "Proyectos" },
        });

        var plan = TreeOperations.PlanMove(arbol, entorno, RamaNormal, 0);

        Assert.False(plan.IsValid);
    }

    [Fact]
    public void ElEntornoComun_NoSeMuevePorArrastre()
    {
        // Pasó de verdad: un arrastre de tres píxeles al ir a pulsar la barra la mandó al
        // fondo del panel, con su botón de vincular ventana detrás, y desde ahí no había
        // forma evidente de devolverla arriba.
        var entorno = Guid.NewGuid();

        var arbol = new TreeSnapshot(new[]
        {
            new WorkspaceNode
            {
                Id = entorno,
                CustomName = "Entorno común de datos",
                Role = NodeRole.EnvironmentRoot,
                SortOrder = -400,
            },
            new WorkspaceNode { Id = RamaNormal, CustomName = "Proyectos", SortOrder = 100 },
        });

        // Ni siquiera reordenarse entre las raíces, que es lo que sí pueden las columnas.
        Assert.False(TreeOperations.PlanMove(arbol, entorno, null, 1).IsValid);
    }

    [Fact]
    public void ElEntornoComun_VuelveArribaAunqueSuOrdenGuardadoDigaOtraCosa()
    {
        // Red de seguridad para las bases de datos que ya quedaron tocadas: la fotografía lo
        // recoloca sola al construirse.
        var entorno = Guid.NewGuid();

        var arbol = new TreeSnapshot(new[]
        {
            new WorkspaceNode { Id = RamaNormal, CustomName = "Proyectos", SortOrder = 100 },
            new WorkspaceNode
            {
                Id = entorno,
                CustomName = "Entorno común de datos",
                Role = NodeRole.EnvironmentRoot,
                SortOrder = 900,
            },
        });

        Assert.Equal(entorno, arbol.Roots[0].Id);
    }

    [Fact]
    public void ElEntornoComun_SiAdmiteRecursosDentro()
    {
        var entorno = Guid.NewGuid();
        var menu = Guid.NewGuid();

        var arbol = new TreeSnapshot(new[]
        {
            new WorkspaceNode
            {
                Id = entorno,
                CustomName = "Entorno común de datos",
                Role = NodeRole.EnvironmentRoot,
            },
            new WorkspaceNode
            {
                Id = menu,
                CustomName = "Proyectos",
                NodeType = NodeType.Resource,
            },
        });

        // Los menús de CMPROYECTOSBIM son recursos web, y ahí es donde tienen que caber.
        var plan = TreeOperations.PlanMove(arbol, menu, entorno, 0);

        Assert.True(plan.IsValid);
    }

    [Fact]
    public void LaProteccionViveEnUnaBandera_NoEnElNombre()
    {
        // Renombrar una columna no debe desprotegerla: si la condición dependiera del
        // texto, llamarla «Pendiente» la dejaría al descubierto.
        var renombrada = new TreeSnapshot(new[]
        {
            new WorkspaceNode { Id = Nuevo, CustomName = "Pendiente de revisar", Role = NodeRole.BoardColumn },
            new WorkspaceNode { Id = RamaNormal, CustomName = "Proyectos" },
        });

        var plan = TreeOperations.PlanMove(renombrada, Nuevo, RamaNormal, 0);

        Assert.False(plan.IsValid);
    }
}
