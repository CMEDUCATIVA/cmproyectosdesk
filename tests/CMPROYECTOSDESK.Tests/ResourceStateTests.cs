using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Estados de los recursos y de las ramas (§10, §11, §12). Es la lógica que decide qué
/// color ve el usuario y qué hace el botón al pulsarlo.
/// </summary>
public class ResourceStateTests
{
    [Theory]
    [InlineData(ResourceState.Closed, ResourceAction.Open)]
    [InlineData(ResourceState.Unlinked, ResourceAction.Open)]
    [InlineData(ResourceState.Active, ResourceAction.Minimize)]
    [InlineData(ResourceState.Minimized, ResourceAction.Restore)]
    [InlineData(ResourceState.NotFound, ResourceAction.Repair)]
    [InlineData(ResourceState.Opening, ResourceAction.None)]
    [InlineData(ResourceState.Closing, ResourceAction.None)]
    public void BotonInteligente_ProponeLaAccionQueTocaSegunElEstado(
        ResourceState state, ResourceAction expected)
    {
        Assert.Equal(expected, ResourceActionService.ActionFor(state));
    }

    [Fact]
    public void RamaConTodoAbierto_EstaActiva()
    {
        var state = ResourceStateService.AggregateBranchState(
            [ResourceState.Active, ResourceState.Minimized, ResourceState.Active]);

        // Minimizado cuenta como abierto: la aplicación sigue viva (§11).
        Assert.Equal(ResourceState.Active, state);
    }

    [Fact]
    public void RamaConTodoCerrado_EstaCerrada()
    {
        var state = ResourceStateService.AggregateBranchState(
            [ResourceState.Closed, ResourceState.Closed]);

        Assert.Equal(ResourceState.Closed, state);
    }

    [Fact]
    public void RamaAMedias_EstaParcialmenteActiva()
    {
        var state = ResourceStateService.AggregateBranchState(
            [ResourceState.Active, ResourceState.Closed]);

        Assert.Equal(ResourceState.PartiallyActive, state);
    }

    [Fact]
    public void RamaVacia_SeConsideraCerrada()
    {
        Assert.Equal(ResourceState.Closed, ResourceStateService.AggregateBranchState([]));
    }

    [Fact]
    public void RecursosRotos_NoInclinanLaBalanza_PeroSeNotan()
    {
        // Un archivo que ya no existe no debe hacer que la rama parezca «a medias»: no está
        // ni abierto ni cerrado, está roto.
        var conAbierto = ResourceStateService.AggregateBranchState(
            [ResourceState.Active, ResourceState.NotFound]);

        var soloRotos = ResourceStateService.AggregateBranchState(
            [ResourceState.NotFound, ResourceState.Error]);

        Assert.Equal(ResourceState.Active, conAbierto);
        Assert.Equal(ResourceState.Error, soloRotos);
    }

    [Fact]
    public void EstadoDeRecurso_SabeSiEstaAbierto()
    {
        Assert.True(new ResourceStatus(ResourceState.Active, null).IsOpen);
        Assert.True(new ResourceStatus(ResourceState.Minimized, null).IsOpen);
        Assert.False(new ResourceStatus(ResourceState.Closed, null).IsOpen);
        Assert.False(new ResourceStatus(ResourceState.NotFound, null).IsOpen);
    }
}
