using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// El nombre de una fila se corta a los veintitrés caracteres.
///
/// El recorte por ancho, que sigue debajo, deja cada fila cortada en un sitio distinto: una
/// rama pierde el ancho de su contador y de sus dos botones, y cada nivel de sangría se
/// lleva catorce píxeles más. El tope por caracteres es lo que devuelve el árbol a plomo.
/// </summary>
public class LabelLengthTests
{
    private static NodeViewModel Nodo(string nombre, NodeType tipo = NodeType.Resource) =>
        new(new WorkspaceNode { NodeType = tipo, CustomName = nombre })
        {
            DisplayName = nombre,
        };

    [Theory]
    [InlineData("OPT-ERP-1")]
    [InlineData("Presupuesto general")]
    [InlineData("Veintitres caracteres..")]
    public void Un_nombre_que_cabe_se_deja_igual(string nombre)
    {
        Assert.Equal(nombre, Nodo(nombre).DisplayLabel);
    }

    [Fact]
    public void Justo_veintitres_no_se_toca()
    {
        var nombre = new string('a', NodeViewModel.MaxLabelLength);

        Assert.Equal(nombre, Nodo(nombre).DisplayLabel);
        Assert.Equal(23, nombre.Length);
    }

    [Fact]
    public void Uno_de_mas_ya_se_recorta()
    {
        var nombre = new string('a', NodeViewModel.MaxLabelLength + 1);

        var visible = Nodo(nombre).DisplayLabel;

        Assert.Equal(new string('a', 23) + "…", visible);
    }

    [Fact]
    public void Se_recorta_un_nombre_largo_de_verdad()
    {
        Assert.Equal(
            "Reproductor de Windows…",
            Nodo("Reproductor de Windows Media").DisplayLabel);
    }

    [Fact]
    public void El_espacio_que_queda_al_final_se_quita()
    {
        // «Windows …» se lee como un error de escritura; «Windows…» se lee como un recorte.
        var visible = Nodo("Reproductor de Windows Media").DisplayLabel;

        Assert.DoesNotContain(" …", visible);
    }

    [Fact]
    public void Las_ramas_se_cortan_por_el_mismo_numero()
    {
        // Es la razón de ser del tope: si las ramas se cortaran por ancho y los recursos por
        // caracteres, el árbol volvería a verse dentado.
        var rama = Nodo("Implementacion BIM en obra civil", NodeType.Branch);
        var recurso = Nodo("Implementacion BIM en obra civil");

        Assert.Equal(recurso.DisplayLabel, rama.DisplayLabel);
        Assert.Equal("Implementacion BIM en o…", rama.DisplayLabel);
    }

    [Fact]
    public void El_entorno_comun_no_se_recorta()
    {
        // Es el nombre del proyecto, va centrado y ocupa la barra entera: nadie le disputa
        // el sitio, y cortarlo dejaría al usuario sin saber en qué proyecto está.
        var entorno = new NodeViewModel(new WorkspaceNode
        {
            NodeType = NodeType.Branch,
            Role = NodeRole.EnvironmentRoot,
            CustomName = "cmeducativa implementacion bim",
        })
        {
            DisplayName = "cmeducativa implementacion bim",
        };

        Assert.Equal("CMEDUCATIVA IMPLEMENTACION BIM", entorno.DisplayLabel);
    }

    [Fact]
    public void El_nombre_guardado_no_cambia()
    {
        // Solo se recorta lo que se pinta. Al renombrar, el cuadro de edición muestra el
        // nombre entero; si aquí se perdiera, un doble clic bastaría para mutilarlo.
        var nodo = Nodo("Reproductor de Windows Media");

        Assert.Equal("Reproductor de Windows Media", nodo.DisplayName);
        Assert.Equal("Reproductor de Windows Media", nodo.Model.CustomName);
        Assert.StartsWith("Reproductor de Windows Media", nodo.TooltipText);
    }

    [Fact]
    public void No_se_parte_un_simbolo_por_la_mitad()
    {
        // Un emoji ocupa dos posiciones en memoria y una sola en pantalla. Contando por
        // posiciones, el corte caería dentro y dejaría el rombo blanco de «esto no se puede
        // dibujar».
        var nombre = new string('a', NodeViewModel.MaxLabelLength - 1) + "🏗️ obra";

        var visible = Nodo(nombre).DisplayLabel;

        Assert.Equal(new string('a', 22) + "🏗️…", visible);
    }

    [Fact]
    public void Un_nombre_vacio_no_rompe_nada()
    {
        Assert.Equal(string.Empty, Nodo(string.Empty).DisplayLabel);
    }
}
