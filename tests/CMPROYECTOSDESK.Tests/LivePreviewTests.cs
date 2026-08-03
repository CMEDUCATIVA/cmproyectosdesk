using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Cuándo una fila tiene algo que enseñar en la vista previa (§16).
///
/// La regla la puso el usuario y es corta: **si la fila no tiene ventana viva, no se enseña
/// nada**. Ni ficha de texto, ni rectángulo vacío. Aquí se fija esa regla, porque es la que
/// se rompería sin querer al tocar cualquier otra cosa del estado.
/// </summary>
public class LivePreviewTests
{
    private static NodeViewModel Recurso(ResourceState estado, long? ventana)
    {
        var nodo = new NodeViewModel(new WorkspaceNode
        {
            NodeType = NodeType.Resource,
            CustomName = "algo",
            Resource = new WorkspaceResource
            {
                ResourceType = ResourceType.OpenWindow,
                Path = @"C:\Programas\algo.exe",
                LastKnownWindowHandle = ventana,
            },
        });

        nodo.State = estado;
        return nodo;
    }

    [Theory]
    [InlineData(ResourceState.Active)]
    [InlineData(ResourceState.Minimized)]
    public void Una_fila_abierta_con_ventana_ensena_vista_previa(ResourceState estado)
    {
        // La minimizada también: está medido que el compositor sigue dibujándola.
        Assert.True(Recurso(estado, 4242).HasLiveWindow);
    }

    [Fact]
    public void Una_fila_cerrada_no_ensena_nada()
    {
        Assert.False(Recurso(ResourceState.Closed, 4242).HasLiveWindow);
    }

    [Fact]
    public void Una_fila_sin_ventana_conocida_no_ensena_nada()
    {
        Assert.False(Recurso(ResourceState.Active, ventana: null).HasLiveWindow);
        Assert.False(Recurso(ResourceState.Active, ventana: 0).HasLiveWindow);
    }

    [Fact]
    public void Una_rama_no_ensena_nada()
    {
        // Una rama no tiene ventana: lo que agrupa la tienen sus hijos.
        var rama = new NodeViewModel(new WorkspaceNode
        {
            NodeType = NodeType.Branch,
            CustomName = "DESARROLLO",
        })
        {
            State = ResourceState.Active,
        };

        Assert.False(rama.HasLiveWindow);
    }

    [Fact]
    public void Con_las_vistas_previas_apagadas_vuelve_el_globo_de_texto()
    {
        // Apagarlas en Ajustes no puede dejar la fila muda: sin burbuja, el globo con el
        // nombre y la ruta vuelve a ser lo único que informa.
        var nodo = Recurso(ResourceState.Active, 4242);

        nodo.LivePreviews = false;

        Assert.False(nodo.HasLiveWindow);
    }

    [Fact]
    public void El_estado_nuevo_se_avisa_para_que_el_globo_se_apague_o_vuelva()
    {
        var nodo = Recurso(ResourceState.Closed, 4242);
        var avisos = new List<string>();

        nodo.PropertyChanged += (_, e) => avisos.Add(e.PropertyName ?? string.Empty);
        nodo.State = ResourceState.Active;

        Assert.Contains(nameof(NodeViewModel.HasLiveWindow), avisos);
    }
}
