using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;
using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.App.Views.Converters;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// El distintivo de estado de los recursos: la palabra en vez del punto.
///
/// Un punto de color hay que aprendérselo. La palabra no, y el sitio para ponerla lo tienen
/// los recursos desde que cedieron las columnas de los botones. Las ramas se quedan con el
/// punto: el suyo resume lo que contienen y no hay palabra corta para «tres de cinco».
/// </summary>
public class StateChipTests
{
    private static NodeViewModel Recurso(ResourceState estado) =>
        new(new WorkspaceNode { NodeType = NodeType.Resource, CustomName = "algo" })
        {
            State = estado,
        };

    [Theory]
    [InlineData(ResourceState.Active, "Abierto")]
    [InlineData(ResourceState.Minimized, "Minimizado")]
    [InlineData(ResourceState.Closed, "Cerrado")]
    [InlineData(ResourceState.Opening, "Abriendo")]
    [InlineData(ResourceState.Closing, "Cerrando")]
    public void Cada_estado_tiene_su_palabra(ResourceState estado, string palabra)
    {
        Assert.Equal(palabra, Recurso(estado).StateChipText);
    }

    [Theory]
    [InlineData(ResourceState.NotFound)]
    [InlineData(ResourceState.Error)]
    [InlineData(ResourceState.Unlinked)]
    public void Los_tres_problemas_se_dicen_igual(ResourceState estado)
    {
        // Para reaccionar basta con saber que hay que mirarlo; el detalle está en la
        // información emergente.
        Assert.Equal("Error", Recurso(estado).StateChipText);
    }

    [Fact]
    public void La_informacion_emergente_si_distingue_los_tres()
    {
        var texto = new ResourceStateToTextConverter();

        object Texto(ResourceState estado) =>
            texto.Convert(estado, typeof(string), string.Empty, CultureInfo.InvariantCulture);

        Assert.Equal("No se encuentra el destino", Texto(ResourceState.NotFound));
        Assert.Equal("Error en la última operación", Texto(ResourceState.Error));
        Assert.Equal("Se perdió el vínculo con la ventana", Texto(ResourceState.Unlinked));
    }

    [Theory]
    [InlineData(ResourceState.Opening)]
    [InlineData(ResourceState.Closing)]
    public void Abriendo_y_cerrando_encienden_los_puntos(ResourceState estado)
    {
        Assert.True(Recurso(estado).IsWorking);
    }

    [Theory]
    [InlineData(ResourceState.Active)]
    [InlineData(ResourceState.Closed)]
    [InlineData(ResourceState.Error)]
    public void Los_estados_quietos_no_animan_nada(ResourceState estado)
    {
        // Importa: una animación viva por fila, con quince filas, es quince temporizadores
        // repintando el panel sin que pase nada.
        Assert.False(Recurso(estado).IsWorking);
    }

    [Fact]
    public void El_distintivo_es_de_los_recursos_y_el_punto_de_las_ramas()
    {
        var recurso = Recurso(ResourceState.Active);

        var rama = new NodeViewModel(new WorkspaceNode
        {
            NodeType = NodeType.Branch,
            CustomName = "DESARROLLO",
        });

        Assert.True(recurso.ShowsStateChip);
        Assert.False(recurso.ShowsStateDot);

        Assert.False(rama.ShowsStateChip);
        Assert.True(rama.ShowsStateDot);
    }

    [Fact]
    public void La_barra_del_entorno_no_lleva_ni_una_cosa_ni_la_otra()
    {
        var entorno = new NodeViewModel(new WorkspaceNode
        {
            NodeType = NodeType.Branch,
            Role = NodeRole.EnvironmentRoot,
            CustomName = "cmeducativa",
        });

        Assert.False(entorno.ShowsStateChip);
        Assert.False(entorno.ShowsStateDot);
    }

    [Fact]
    public void Al_cambiar_de_estado_se_avisa_de_la_palabra_y_de_la_animacion()
    {
        // Sin este aviso el distintivo se quedaría diciendo «Cerrado» con la ventana ya
        // abierta: el enlace no tiene forma de enterarse por su cuenta.
        var nodo = Recurso(ResourceState.Closed);
        var avisos = new List<string>();

        nodo.PropertyChanged += (_, e) => avisos.Add(e.PropertyName ?? string.Empty);

        nodo.State = ResourceState.Opening;

        Assert.Contains(nameof(NodeViewModel.StateChipText), avisos);
        Assert.Contains(nameof(NodeViewModel.IsWorking), avisos);
    }

    [Theory]
    [InlineData(ResourceState.Active)]
    [InlineData(ResourceState.Minimized)]
    [InlineData(ResourceState.Closed)]
    [InlineData(ResourceState.Opening)]
    [InlineData(ResourceState.Error)]
    public void La_palabra_contrasta_con_su_propio_color(ResourceState estado)
    {
        // El distintivo va relleno a pleno color, así que la palabra no puede llevar un
        // color fijo: sobre el verde y sobre el gris hay que escribir en negro. Se comprueba
        // el mínimo de la norma para texto pequeño.
        var fondo = Color(new ResourceStateToBrushConverter(), estado);
        var texto = Color(new ResourceStateToChipForegroundConverter(), estado);

        var ratio = ColorContrast.Ratio(
            new Rgb(texto.R, texto.G, texto.B),
            new Rgb(fondo.R, fondo.G, fondo.B));

        Assert.True(ratio >= 4.5, $"Contraste de {ratio:0.00} sobre {estado}.");
    }

    [Fact]
    public void Los_pinceles_se_reutilizan_y_estan_congelados()
    {
        // Se pide uno por fila y por cambio de estado. Crear pinceles nuevos cada vez es
        // basura que hay que recoger, y sin congelar obligan a WPF a vigilarlos.
        var chip = new ResourceStateToChipForegroundConverter();

        var primero = chip.Convert(
            ResourceState.Minimized, typeof(Brush), string.Empty, CultureInfo.InvariantCulture);
        var segundo = chip.Convert(
            ResourceState.Minimized, typeof(Brush), string.Empty, CultureInfo.InvariantCulture);

        Assert.Same(primero, segundo);
        Assert.True(((SolidColorBrush)primero).IsFrozen);
    }

    [Fact]
    public void Recien_lanzado_sigue_diciendo_abriendo_aunque_no_haya_ventana()
    {
        // El fallo que se corrige: la comprobación posterior no encontraba ventana —el
        // programa aún estaba arrancando—, devolvía «Cerrado» y el usuario veía el mismo
        // cartel que antes de pulsar.
        var nodo = Recurso(ResourceState.Closed);

        nodo.BeginOpening();

        Assert.Equal(ResourceState.Opening, nodo.State);
        Assert.True(nodo.IsOpeningExpected);
        Assert.Equal("Abriendo", nodo.StateChipText);
    }

    [Fact]
    public void Cuando_ya_se_sabe_que_ha_pasado_se_retira_el_margen()
    {
        var nodo = Recurso(ResourceState.Closed);

        nodo.BeginOpening();
        nodo.EndOpening();

        Assert.False(nodo.IsOpeningExpected);
    }

    [Fact]
    public void Los_puntos_tambien_se_encienden_con_la_fila_pulsada()
    {
        // Dos motivos, un solo interruptor: si fueran dos disparadores animando el mismo
        // texto, al soltarse uno pararía la animación del otro.
        var nodo = Recurso(ResourceState.Closed);

        Assert.False(nodo.ShowsDots);

        nodo.ShowsProgress = true;
        Assert.True(nodo.ShowsDots);

        nodo.ShowsProgress = false;
        nodo.State = ResourceState.Closing;
        Assert.True(nodo.ShowsDots);
    }

    private static Color Color(IValueConverter converter, ResourceState estado) =>
        ((SolidColorBrush)converter.Convert(
            estado, typeof(Brush), string.Empty, CultureInfo.InvariantCulture)).Color;
}
