using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.Persistence;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Persistencia real contra un archivo SQLite temporal (§29: persistencia, restauración
/// tras reiniciar, importación de estructura). No se usan dobles de prueba a propósito:
/// lo que hay que verificar es que el esquema, las claves foráneas y las transacciones
/// hacen lo que se espera, y eso solo lo demuestra la base de datos de verdad.
/// </summary>
[Collection(SqliteCollection.Name)]
public class SqlitePersistenceTests : IDisposable
{
    private readonly string _databasePath;
    private readonly CMPROYECTOSDESKDatabase _database;
    private readonly SqliteTreeRepository _repository;

    public SqlitePersistenceTests()
    {
        _databasePath = Path.Combine(Path.GetTempPath(), $"cmproyectosdesk-test-{Guid.NewGuid():N}.db");
        _database = new CMPROYECTOSDESKDatabase(_databasePath, NullLogger<CMPROYECTOSDESKDatabase>.Instance);
        _repository = new SqliteTreeRepository(_database, NullLogger<SqliteTreeRepository>.Instance);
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

    private TreeManagementService CreateService() =>
        new(_repository, NullLogger<TreeManagementService>.Instance);

    /// <summary>
    /// Crea una rama y comprueba que salió. Crear una rama devuelve <c>null</c> cuando el
    /// destino no la admite —dentro de una columna del tablero—, y en estas pruebas eso
    /// sería un fallo, no un caso previsto.
    /// </summary>
    private static async Task<WorkspaceNode> NewBranch(
        TreeManagementService service, Guid? parentId, string name)
    {
        var node = await service.CreateBranchAsync(parentId, name);

        Assert.NotNull(node);
        return node!;
    }

    [Fact]
    public async Task Migracion_CreaElEsquemaYEsIdempotente()
    {
        await _database.MigrateAsync();
        await _database.MigrateAsync();

        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' ORDER BY name";

        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync();
        while (await reader.ReadAsync())
        {
            tables.Add(reader.GetString(0));
        }

        // Las seis tablas que exige el §21.
        Assert.Contains("Nodes", tables);
        Assert.Contains("Resources", tables);
        Assert.Contains("WindowLayouts", tables);
        Assert.Contains("Settings", tables);
        Assert.Contains("Tags", tables);
        Assert.Contains("NodeTags", tables);
    }

    [Fact]
    public async Task JerarquiaCompleta_SobreviveAlCierreDeLaAplicacion()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var bim = await NewBranch(service,null, "IMPLEMENTACION BIM");
        var divinfra = await NewBranch(service,bim.Id, "DIVINFRA");
        var oir = await NewBranch(service,divinfra.Id, "OIR");
        await NewBranch(service,oir.Id, "INVESTIGACION");
        await service.SetExpandedAsync(divinfra.Id, true);

        // Una instancia nueva del servicio equivale a volver a abrir CMPROYECTOSDESK.
        var reabierto = CreateService();
        var tree = await reabierto.ReloadAsync();

        Assert.Equal(4, tree.Count);
        Assert.Single(tree.Roots);
        Assert.Equal("IMPLEMENTACION BIM", tree.Roots[0].CustomName);
        Assert.Equal(3, tree.DepthOf(tree.All.Single(n => n.CustomName == "INVESTIGACION").Id));
        Assert.True(tree.Find(divinfra.Id)!.IsExpanded);
    }

    [Fact]
    public async Task NombrePersonalizado_SeMantieneTrasReabrir()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var nodo = await service.CreateResourceAsync(
            null,
            "NTP ISO 19650-1.pdf - Google Chrome",
            new WorkspaceResource { ResourceType = ResourceType.WebPage, Url = "https://example.org/iso" });

        await service.RenameAsync(nodo.Id, "Investigacion ISO 19650 para clase OIR");

        var reabierto = CreateService();
        var tree = await reabierto.ReloadAsync();
        var recuperado = tree.Find(nodo.Id)!;

        Assert.Equal("Investigacion ISO 19650 para clase OIR", recuperado.CustomName);
        Assert.Equal("https://example.org/iso", recuperado.Resource!.Url);
        Assert.Equal(ResourceType.WebPage, recuperado.Resource.ResourceType);
    }

    [Fact]
    public async Task MoverUnaRama_SeGuardaDeInmediato_ConSusHijos()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var origen = await NewBranch(service,null, "Origen");
        var destino = await NewBranch(service,null, "Destino");
        var rama = await NewBranch(service,origen.Id, "Rama");
        var hijo = await NewBranch(service,rama.Id, "Hijo");

        var plan = await service.MoveAsync(rama.Id, destino.Id, 0);
        Assert.True(plan.IsValid);

        var reabierto = CreateService();
        var tree = await reabierto.ReloadAsync();

        Assert.Equal(destino.Id, tree.Find(rama.Id)!.ParentId);

        // El hijo sigue colgando de la rama movida, así que ha viajado con ella.
        Assert.Equal(rama.Id, tree.Find(hijo.Id)!.ParentId);
        Assert.Equal(2, tree.DepthOf(hijo.Id));
    }

    [Fact]
    public async Task MovimientoQueCrearriaUnCiclo_NoLlegaAEscribirse()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var padre = await NewBranch(service,null, "Padre");
        var hijo = await NewBranch(service,padre.Id, "Hijo");

        var plan = await service.MoveAsync(padre.Id, hijo.Id, 0);

        Assert.False(plan.IsValid);

        var reabierto = CreateService();
        var tree = await reabierto.ReloadAsync();

        Assert.Null(tree.Find(padre.Id)!.ParentId);
        Assert.Equal(padre.Id, tree.Find(hijo.Id)!.ParentId);
    }

    [Fact]
    public async Task EliminarUnaRama_BorraSuDescendenciaEnCascada()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var raiz = await NewBranch(service,null, "Raiz");
        var media = await NewBranch(service,raiz.Id, "Media");
        await service.CreateResourceAsync(
            media.Id, "Documento", new WorkspaceResource { ResourceType = ResourceType.WordDocument, Path = @"C:\doc.docx" });

        await service.DeleteAsync(raiz.Id);

        var tree = await CreateService().ReloadAsync();
        Assert.Equal(0, tree.Count);

        // El recurso del nieto también debe haberse ido con la cascada.
        await using var connection = _database.OpenConnection();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM Resources";
        Assert.Equal(0L, (long)(await command.ExecuteScalarAsync())!);
    }

    [Fact]
    public async Task OrdenDeLosHermanos_SeConservaTrasReabrir()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var raiz = await NewBranch(service,null, "Raiz");
        var a = await NewBranch(service,raiz.Id, "A");
        var b = await NewBranch(service,raiz.Id, "B");
        var c = await NewBranch(service,raiz.Id, "C");

        await service.MoveAsync(c.Id, raiz.Id, 0);

        var tree = await CreateService().ReloadAsync();
        var orden = tree.ChildrenOf(raiz.Id).Select(n => n.CustomName).ToArray();

        Assert.Equal(new[] { "C", "A", "B" }, orden);
        Assert.Equal(new[] { c.Id, a.Id, b.Id }, tree.ChildrenOf(raiz.Id).Select(n => n.Id).ToArray());
    }

    [Fact]
    public async Task Ajustes_SeGuardanYSeVuelvenALeer()
    {
        var settings = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await settings.LoadAsync();

        Assert.Equal(PanelEdge.Left, settings.Current.Edge);

        await settings.SaveAsync(new ApplicationSettings
        {
            Edge = PanelEdge.Right,
            PanelWidth = 420,
            HideDelayMs = 1200,
            Hotkey = "Ctrl+Shift+P",
            MonitorDeviceName = @"\\.\DISPLAY1",
            AllowForceClose = true,
        });

        var recargados = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await recargados.LoadAsync();

        Assert.Equal(PanelEdge.Right, recargados.Current.Edge);
        Assert.Equal(420, recargados.Current.PanelWidth);
        Assert.Equal(1200, recargados.Current.HideDelayMs);
        Assert.Equal("Ctrl+Shift+P", recargados.Current.Hotkey);
        Assert.Equal(@"\\.\DISPLAY1", recargados.Current.MonitorDeviceName);
        Assert.True(recargados.Current.AllowForceClose);
    }

    [Fact]
    public async Task ColoresPersonalizados_SeGuardanYSeVuelvenALeer()
    {
        var settings = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await settings.LoadAsync();

        // De fábrica se sigue el tema de Windows (§3).
        Assert.False(settings.Current.UseCustomColors);

        await settings.SaveAsync(new ApplicationSettings
        {
            UseCustomColors = true,
            HeaderColor = "#FF101010",
            BodyColor = "#FF000000",
            TextColor = "#FFE8D9A0",
            AccentColorOverride = "#FFC42B1C",
            PanelOpacityPercent = 100,
        });

        var recargados = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await recargados.LoadAsync();

        Assert.True(recargados.Current.UseCustomColors);
        Assert.Equal("#FF101010", recargados.Current.HeaderColor);
        Assert.Equal("#FF000000", recargados.Current.BodyColor);
        Assert.Equal("#FFE8D9A0", recargados.Current.TextColor);
        Assert.Equal("#FFC42B1C", recargados.Current.AccentColorOverride);
        Assert.Equal(100, recargados.Current.PanelOpacityPercent);
    }

    [Fact]
    public async Task ColorDeEnfasisVacio_SignificaSeguirElDeWindows()
    {
        var settings = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await settings.LoadAsync();

        await settings.SaveAsync(new ApplicationSettings
        {
            UseCustomColors = true,
            AccentColorOverride = string.Empty,
        });

        var recargados = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await recargados.LoadAsync();

        // Una cadena vacía debe conservarse tal cual y no caer al valor por defecto: es un
        // valor con significado propio, no un dato ausente.
        Assert.Equal(string.Empty, recargados.Current.AccentColorOverride);
    }

    [Theory]
    [InlineData(10)]
    [InlineData(30)]
    [InlineData(60)]
    [InlineData(0)]
    public async Task ElIntervaloDeGuardadoAutomaticoSeConserva(int minutos)
    {
        // Los ajustes se guardan clave por clave: uno nuevo que no se añada a mano se pierde
        // sin decir nada. Por eso esto se comprueba, y también el cero, que no es «no hay
        // valor» sino «desactivado».
        var settings = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await settings.LoadAsync();

        await settings.SaveAsync(new ApplicationSettings { AutoSaveMinutes = minutos });

        var recargados = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await recargados.LoadAsync();

        Assert.Equal(minutos, recargados.Current.AutoSaveMinutes);
    }

    [Fact]
    public async Task LaRespuestaSobreConvertirLosVinculosSeConserva()
    {
        // Se pregunta una sola vez, así que si la respuesta no se guardara se preguntaría en
        // cada arranque. Y el «no» tiene que sobrevivir igual que el «sí».
        var settings = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await settings.LoadAsync();

        await settings.SaveAsync(new ApplicationSettings
        {
            ConvertLinksToSaved = false,
            ConvertLinksAsked = true,
        });

        var recargados = new SqliteSettingsService(_database, NullLogger<SqliteSettingsService>.Instance);
        await recargados.LoadAsync();

        Assert.False(recargados.Current.ConvertLinksToSaved);
        Assert.True(recargados.Current.ConvertLinksAsked);
    }

    [Fact]
    public async Task LaMemoriaDeUnProgramaSobreviveAlReinicio()
    {
        // Es el sentido de todo el guardado automático: que lo aprendido de un programa siga
        // ahí después de cerrarlo todo. Y contra la base de verdad, porque de paso se está
        // comprobando que la migración añadió las columnas.
        var service = CreateService();
        await service.ReloadAsync();

        var rama = await NewBranch(service, null, "Trabajo");

        var nodo = await service.CreateResourceAsync(rama.Id, "Word", new WorkspaceResource
        {
            ResourceType = ResourceType.OpenWindow,
            Path = "C:\\Archivos\\WINWORD.EXE",
            ExecutablePath = "C:\\Archivos\\WINWORD.EXE",
        });

        var recurso = nodo.Resource!;
        recurso.LastCommandLine = "\"WINWORD.EXE\" \"D:\\acta.docx\"";
        recurso.LastWorkingDirectory = "D:\\";

        await _repository.UpdateResourceAsync(recurso);

        var recargado = (await CreateService().ReloadAsync())
            .ChildrenOf(rama.Id)
            .Single()
            .Resource!;

        Assert.Equal("\"WINWORD.EXE\" \"D:\\acta.docx\"", recargado.LastCommandLine);
        Assert.Equal("D:\\", recargado.LastWorkingDirectory);
    }

    [Fact]
    public async Task GuardarLaMemoriaMuchasVecesNoDuplicaLaFicha()
    {
        var service = CreateService();
        await service.ReloadAsync();

        var rama = await NewBranch(service, null, "Trabajo");

        var nodo = await service.CreateResourceAsync(rama.Id, "Word", new WorkspaceResource
        {
            ResourceType = ResourceType.OpenWindow,
            Path = "C:\\Archivos\\WINWORD.EXE",
        });

        var recurso = nodo.Resource!;

        for (var vuelta = 0; vuelta < 5; vuelta++)
        {
            recurso.LastCommandLine = $"\"WINWORD.EXE\" /vuelta{vuelta}";
            await _repository.UpdateResourceAsync(recurso);
        }

        var hijos = (await CreateService().ReloadAsync()).ChildrenOf(rama.Id);

        // Cinco guardados, una sola ficha, con lo último que se supo.
        Assert.Single(hijos);
        Assert.Equal("\"WINWORD.EXE\" /vuelta4", hijos.Single().Resource!.LastCommandLine);
    }

    [Fact]
    public async Task ArbolGrande_SeCargaEnUnTiempoRazonable()
    {
        // §30 pide soportar cientos o miles de nodos sin degradarse.
        var service = CreateService();
        await service.ReloadAsync();

        var raiz = await NewBranch(service,null, "Raiz");

        for (var i = 0; i < 200; i++)
        {
            await NewBranch(service,raiz.Id, $"Rama {i:D3}");
        }

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var tree = await CreateService().ReloadAsync();
        reloj.Stop();

        Assert.Equal(201, tree.Count);
        Assert.Equal(200, tree.ChildrenOf(raiz.Id).Count);
        Assert.True(
            reloj.ElapsedMilliseconds < 1500,
            $"Cargar 201 nodos tardó {reloj.ElapsedMilliseconds} ms.");
    }
}
