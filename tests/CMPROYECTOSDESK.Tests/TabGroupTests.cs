using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.Persistence;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Vincular una ventana de navegador entera.
///
/// La regla de siempre —un vínculo es una cosa individual— no cambia: un grupo **es** una
/// cosa, la ventana con lo que tenía dentro. Lo que no se hace es guardar cuarenta páginas
/// sueltas, porque al activarlas saldrían cuarenta ventanas.
/// </summary>
[Collection(SqliteCollection.Name)]
public class TabGroupTests : IDisposable
{
    private static readonly BrowserInfo Chrome = new()
    {
        Key = "Google Chrome",
        DisplayName = "Google Chrome",
        ExecutablePath = @"C:\Program Files\Google\Chrome\Application\chrome.exe",
        IsChromium = true,
        IsDefault = true,
    };

    private static readonly BrowserInfo Edge = new()
    {
        Key = "Microsoft Edge",
        DisplayName = "Microsoft Edge",
        ExecutablePath = @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
        IsChromium = true,
        IsDefault = false,
    };

    [Fact]
    public void El_grupo_guarda_todas_sus_direcciones_y_la_primera_como_suya()
    {
        var grupo = ResourceFactory.FromTabGroup(
            ["ejemplo.com/uno", "https://ejemplo.com/dos"]);

        Assert.Equal(ResourceType.TabGroup, grupo.ResourceType);
        Assert.Equal(2, grupo.TabUrls.Count);

        // La primera va también en Url: así el estado, la búsqueda y la información
        // emergente tratan el grupo como una página y no necesitan saber que existe.
        Assert.Equal(grupo.TabUrls[0], grupo.Url);
        Assert.StartsWith("https://", grupo.TabUrls[0]);
    }

    [Fact]
    public void Las_pestañas_repetidas_se_guardan_una_vez()
    {
        // Pasa constantemente: tres pestañas del mismo tablero abiertas por descuido.
        var grupo = ResourceFactory.FromTabGroup(
            ["https://ejemplo.com/uno", "https://ejemplo.com/uno", "https://ejemplo.com/dos"]);

        Assert.Equal(2, grupo.TabUrls.Count);
    }

    [Fact]
    public void Un_grupo_sin_direcciones_no_se_crea()
    {
        Assert.Throws<ArgumentException>(() => ResourceFactory.FromTabGroup([]));
    }

    [Fact]
    public void Todas_las_direcciones_van_en_la_misma_orden()
    {
        // Es la clave de que el grupo abra **una** ventana: Chromium reparte en pestañas de
        // la misma ventana las direcciones que le llegan juntas. Lanzarlas de una en una
        // daría una ventana por pestaña.
        var grupo = ResourceFactory.FromTabGroup(
            ["https://uno.com", "https://dos.com", "https://tres.com"]);

        var argumentos = ShellResourceLauncher.BuildBrowserArguments(
            Chrome, grupo, LaunchOptions.Default, grupo.TabUrls);

        Assert.Contains("--new-window", argumentos);
        Assert.Contains("\"https://uno.com\"", argumentos);
        Assert.Contains("\"https://dos.com\"", argumentos);
        Assert.Contains("\"https://tres.com\"", argumentos);
    }

    [Fact]
    public void Un_grupo_privado_se_pide_de_incognito()
    {
        var grupo = ResourceFactory.FromTabGroup(
            ["https://uno.com", "https://dos.com"], privateWindow: true);

        var argumentos = ShellResourceLauncher.BuildBrowserArguments(
            Chrome, grupo, LaunchOptions.Default with { Private = true }, grupo.TabUrls);

        Assert.Contains("--incognito", argumentos);
    }

    [Fact]
    public void Edge_lo_llama_de_otra_manera()
    {
        var pagina = ResourceFactory.FromUrl("https://uno.com", privateWindow: true);

        var argumentos = ShellResourceLauncher.BuildBrowserArguments(
            Edge, pagina, LaunchOptions.Default with { Private = true }, [pagina.Url!]);

        Assert.Contains("--inprivate", argumentos);
        Assert.DoesNotContain("--incognito", argumentos);
    }

    [Fact]
    public void En_modo_aplicacion_solo_cabe_una()
    {
        // Una ventana de aplicación no tiene pestañas: meterle tres direcciones sería pedir
        // algo que el navegador no puede dar.
        var grupo = ResourceFactory.FromTabGroup(["https://uno.com", "https://dos.com"]);

        var argumentos = ShellResourceLauncher.BuildBrowserArguments(
            Chrome, grupo, LaunchOptions.Default with { AppMode = true }, grupo.TabUrls);

        Assert.Contains("--app=\"https://uno.com\"", argumentos);
        Assert.DoesNotContain("dos.com", argumentos);
    }

    [Fact]
    public void Una_pagina_suelta_no_hereda_la_ventana_de_la_que_sale()
    {
        // Es lo que la hace independiente: al pulsarla se abre en ventana propia en vez de
        // ir a buscar la pestaña que había entre otras cuarenta. La ventana que el panel
        // abra después sí será suya, y el clic la minimizará como cualquier otra fila.
        var pagina = ResourceFactory.FromUrl("https://ejemplo.com");

        Assert.Null(pagina.LastKnownWindowHandle);
    }

    // ------------------------------------------------------------------ persistencia

    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"cmproyectosdesk-grupos-{Guid.NewGuid():N}.db");

    private CMPROYECTOSDESKDatabase? _database;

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

    [Fact]
    public async Task Las_pestañas_sobreviven_al_cierre_del_programa()
    {
        // Es el sentido entero del vínculo: mañana esa ventana del navegador ya no existe.
        _database = new CMPROYECTOSDESKDatabase(_databasePath, NullLogger<CMPROYECTOSDESKDatabase>.Instance);

        var repository = new SqliteTreeRepository(
            _database, NullLogger<SqliteTreeRepository>.Instance);

        var direcciones = new[] { "https://uno.com/a", "https://dos.com/b", "https://tres.com/c" };

        var node = new WorkspaceNode
        {
            NodeType = NodeType.Resource,
            CustomName = "Trabajo de la mañana",
            Resource = ResourceFactory.FromTabGroup(direcciones),
        };

        await repository.AddAsync(node);

        var loaded = (await repository.GetAllAsync()).Single(n => n.Id == node.Id);

        Assert.Equal(ResourceType.TabGroup, loaded.Resource!.ResourceType);
        Assert.Equal(direcciones, loaded.Resource.TabUrls);
    }

    [Fact]
    public async Task Un_recurso_normal_sigue_sin_pestañas()
    {
        // La columna nueva es opcional: los vínculos de siempre no la usan y tienen que
        // seguir leyéndose sin sobresaltos.
        _database = new CMPROYECTOSDESKDatabase(_databasePath, NullLogger<CMPROYECTOSDESKDatabase>.Instance);

        var repository = new SqliteTreeRepository(
            _database, NullLogger<SqliteTreeRepository>.Instance);

        var node = new WorkspaceNode
        {
            NodeType = NodeType.Resource,
            CustomName = "Una página",
            Resource = ResourceFactory.FromUrl("https://ejemplo.com"),
        };

        await repository.AddAsync(node);

        var loaded = (await repository.GetAllAsync()).Single(n => n.Id == node.Id);

        Assert.Empty(loaded.Resource!.TabUrls);
    }
}
