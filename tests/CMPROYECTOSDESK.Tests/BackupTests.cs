using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.Persistence;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Guardar el panel en un archivo y volver a montarlo desde él.
///
/// Es la red de seguridad del usuario: llevarse el panel a otro equipo, tener una copia antes
/// de reorganizarlo a lo bruto y recuperarlo si algo se pierde. Por eso aquí se comprueba lo
/// que de verdad importa: que lo que sale es lo mismo que entra, y que un archivo que no vale
/// no se lleva por delante lo que ya había.
/// </summary>
[Collection(SqliteCollection.Name)]
public class BackupTests : IDisposable
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"cmproyectosdesk-copia-{Guid.NewGuid():N}.db");

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        foreach (var file in new[] { _databasePath, _databasePath + "-wal", _databasePath + "-shm" })
        {
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        }

        GC.SuppressFinalize(this);
    }

    private TreeManagementService Tree()
    {
        var database = new CMPROYECTOSDESKDatabase(_databasePath, NullLogger<CMPROYECTOSDESKDatabase>.Instance);

        var repository = new SqliteTreeRepository(
            database, NullLogger<SqliteTreeRepository>.Instance);

        return new TreeManagementService(repository, NullLogger<TreeManagementService>.Instance);
    }

    [Fact]
    public void Lo_que_sale_es_lo_que_entra()
    {
        var rama = new WorkspaceNode { CustomName = "DESARROLLO", SortOrder = 100 };

        var pagina = new WorkspaceNode
        {
            ParentId = rama.Id,
            NodeType = NodeType.Resource,
            CustomName = "Documentos",
            SortOrder = 100,
            Resource = ResourceFactory.FromTabGroup(["https://uno.com", "https://dos.com"]),
        };

        var copia = WorkspaceBackup.From(
            [rama, pagina], new ApplicationSettings { PanelWidth = 400 }, "EQUIPO-1");

        var leida = WorkspaceBackup.FromJson(copia.ToJson());

        Assert.NotNull(leida);
        Assert.Equal(2, leida!.Nodes.Count);
        Assert.Equal(400, leida.Settings!.PanelWidth);
        Assert.Equal("EQUIPO-1", leida.Machine);

        var grupo = leida.Nodes.Single(n => n.NodeType == NodeType.Resource).Resource!;

        Assert.Equal(ResourceType.TabGroup, grupo.ResourceType);
        Assert.Equal(2, grupo.TabUrls.Count);
    }

    [Fact]
    public void El_archivo_es_texto_legible()
    {
        // A propósito: quien abra la copia tiene que poder ver qué guardó, y arreglarla a
        // mano si algo se tuerce.
        var copia = WorkspaceBackup.From(
            [new WorkspaceNode { CustomName = "MARKETING" }],
            new ApplicationSettings(),
            "EQUIPO-1");

        var json = copia.ToJson();

        Assert.Contains("MARKETING", json, StringComparison.Ordinal);
        Assert.Contains("\n", json, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("esto no es json")]
    [InlineData("{\"otra\":\"cosa\"}")]
    public void Un_archivo_que_no_vale_se_rechaza(string contenido)
    {
        // Rechazarlo es la única respuesta segura: importar medio panel sería peor que no
        // importar nada.
        Assert.Null(WorkspaceBackup.FromJson(contenido));
    }

    [Fact]
    public async Task Importar_sustituye_el_panel_entero()
    {
        var tree = Tree();
        await tree.ReloadAsync();

        var vieja = await tree.CreateBranchAsync(null, "LO DE ANTES");
        Assert.NotNull(vieja);

        var rama = new WorkspaceNode { CustomName = "LO NUEVO", SortOrder = 100 };
        var hija = new WorkspaceNode { ParentId = rama.Id, CustomName = "DENTRO", SortOrder = 100 };

        await tree.ReplaceAllAsync([rama, hija]);

        Assert.Single(tree.Current.Roots);
        Assert.Equal("LO NUEVO", tree.Current.Roots[0].CustomName);
        Assert.Equal("DENTRO", tree.Current.ChildrenOf(rama.Id).Single().CustomName);
    }

    [Fact]
    public async Task Un_hijo_puede_venir_antes_que_su_padre_en_el_archivo()
    {
        // Una copia puede venir en cualquier orden, o editada a mano. Guardar al hijo antes
        // que al padre haría fallar la clave externa y perder medio árbol.
        var tree = Tree();
        await tree.ReloadAsync();

        var rama = new WorkspaceNode { CustomName = "PADRE", SortOrder = 100 };
        var hija = new WorkspaceNode { ParentId = rama.Id, CustomName = "HIJA", SortOrder = 100 };

        await tree.ReplaceAllAsync([hija, rama]);

        Assert.Single(tree.Current.Roots);
        Assert.Equal("HIJA", tree.Current.ChildrenOf(rama.Id).Single().CustomName);
    }

    [Fact]
    public async Task Un_nodo_huerfano_se_sube_a_raiz_en_vez_de_perderse()
    {
        var tree = Tree();
        await tree.ReloadAsync();

        var huerfana = new WorkspaceNode
        {
            ParentId = Guid.NewGuid(),      // un padre que no viene en la copia
            CustomName = "SUELTA",
            SortOrder = 100,
        };

        await tree.ReplaceAllAsync([huerfana]);

        Assert.Single(tree.Current.Roots);
        Assert.Equal("SUELTA", tree.Current.Roots[0].CustomName);
    }
}
