using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.Persistence;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Dónde cae lo que se añade desde un menú.
///
/// La regla: suelto en el nivel principal y el primero, nunca dentro de lo que estuviera
/// seleccionado. Antes entraba en la selección y desaparecía dentro de una rama cerrada,
/// que era justo lo que confundía.
/// </summary>
[Collection(SqliteCollection.Name)]
public class LooseResourceTests : IDisposable
{
    private readonly string _databasePath;
    private readonly CMPROYECTOSDESKDatabase _database;
    private readonly TreeManagementService _tree;

    public LooseResourceTests()
    {
        _databasePath = Path.Combine(Path.GetTempPath(), $"cmproyectosdesk-suelto-{Guid.NewGuid():N}.db");
        _database = new CMPROYECTOSDESKDatabase(_databasePath, NullLogger<CMPROYECTOSDESKDatabase>.Instance);

        var repository = new SqliteTreeRepository(
            _database, NullLogger<SqliteTreeRepository>.Instance);

        _tree = new TreeManagementService(repository, NullLogger<TreeManagementService>.Instance);
    }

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

    private static WorkspaceResource Page(string url) => ResourceFactory.FromUrl(url);

    [Fact]
    public async Task Lo_nuevo_queda_en_el_nivel_principal()
    {
        var rama = await _tree.CreateBranchAsync(null, "PROYECTOS");
        Assert.NotNull(rama);

        var nodo = await _tree.CreateLooseResourceAsync("Suelto", Page("https://ejemplo.es"));

        Assert.Null(nodo.ParentId);
        Assert.Empty(_tree.Current.ChildrenOf(rama!.Id));
    }

    [Fact]
    public async Task Lo_nuevo_queda_el_primero()
    {
        await _tree.CreateBranchAsync(null, "PRIMERA");
        await _tree.CreateBranchAsync(null, "SEGUNDA");

        var nodo = await _tree.CreateLooseResourceAsync("Recién añadido", Page("https://ejemplo.es"));

        Assert.Equal(nodo.Id, _tree.Current.Roots[0].Id);
    }

    [Fact]
    public async Task Varias_altas_seguidas_mantienen_la_ultima_arriba()
    {
        // Cada alta se pone delante de la anterior: lo que acabas de añadir es lo que
        // buscas con la vista, y tenerlo siempre en el mismo sitio lo hace previsible.
        await _tree.CreateLooseResourceAsync("Primero", Page("https://uno.es"));
        await _tree.CreateLooseResourceAsync("Segundo", Page("https://dos.es"));
        var tercero = await _tree.CreateLooseResourceAsync("Tercero", Page("https://tres.es"));

        var nombres = _tree.Current.Roots.Select(r => r.CustomName).ToArray();

        Assert.Equal(tercero.Id, _tree.Current.Roots[0].Id);
        Assert.Equal(["Tercero", "Segundo", "Primero"], nombres);
    }

    [Fact]
    public async Task Nada_se_coloca_por_encima_del_entorno_comun()
    {
        // El entorno común es una cabecera fija. Que un archivo recién añadido apareciera
        // por encima de ella dejaría el panel con aspecto de estar roto.
        await _tree.CreateSystemBranchAsync(
            SampleTreeSeeder.EntornoComunId, "ENTORNO COMÚN DE DATOS", -400, NodeRole.EnvironmentRoot);

        await _tree.ReloadAsync();
        await _tree.CreateBranchAsync(null, "PROYECTOS");

        var nodo = await _tree.CreateLooseResourceAsync("Suelto", Page("https://ejemplo.es"));

        Assert.True(_tree.Current.Roots[0].IsEnvironmentRoot);
        Assert.Equal(nodo.Id, _tree.Current.Roots[1].Id);
    }

    [Fact]
    public async Task En_un_arbol_vacio_tambien_funciona()
    {
        var nodo = await _tree.CreateLooseResourceAsync("Único", Page("https://ejemplo.es"));

        Assert.Single(_tree.Current.Roots);
        Assert.Equal(nodo.Id, _tree.Current.Roots[0].Id);
    }

    [Fact]
    public async Task El_recurso_se_guarda_con_el_nodo()
    {
        var nodo = await _tree.CreateLooseResourceAsync("Página", Page("https://ejemplo.es"));

        await _tree.ReloadAsync();
        var releido = _tree.Current.Find(nodo.Id);

        Assert.NotNull(releido);
        Assert.Equal(ResourceType.WebPage, releido!.Resource?.ResourceType);
        Assert.Contains("ejemplo.es", releido.Resource?.Url ?? string.Empty, StringComparison.Ordinal);
    }
}
