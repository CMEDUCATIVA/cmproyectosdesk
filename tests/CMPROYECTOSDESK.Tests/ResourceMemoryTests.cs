using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// La memoria de los programas vinculados: qué se aprende, cuándo se guarda y —sobre todo—
/// que guardar dos veces no crea dos fichas.
/// </summary>
public class ResourceMemoryTests
{
    private static WorkspaceResource Programa() => new()
    {
        ResourceType = ResourceType.OpenWindow,
        Path = "C:\\Archivos\\WINWORD.EXE",
        ExecutablePath = "C:\\Archivos\\WINWORD.EXE",
    };

    private static WindowReference Ventana(int proceso = 100, string titulo = "Acta - Word") => new()
    {
        Handle = 4242,
        Title = titulo,
        ClassName = "OpusApp",
        ProcessId = proceso,
        ProcessName = "WINWORD",
    };

    private static (ResourceMemoryService Memoria, RepositorioFalso Repositorio) Crear(
        ProcessDetails? datos)
    {
        var repositorio = new RepositorioFalso();

        var memoria = new ResourceMemoryService(
            new LectorFalso(datos),
            new SinProyecto(),
            repositorio,
            NullLogger<ResourceMemoryService>.Instance);

        return (memoria, repositorio);
    }

    [Fact]
    public async Task AprendeLaLineaDeOrdenesYLaGuarda()
    {
        var (memoria, repositorio) = Crear(
            new ProcessDetails("C:\\Archivos\\WINWORD.EXE", "\"WINWORD.EXE\" \"D:\\acta.docx\"", "D:\\"));

        var recurso = Programa();

        Assert.True(memoria.Observe(recurso, Ventana()));
        Assert.Equal("\"WINWORD.EXE\" \"D:\\acta.docx\"", recurso.LastCommandLine);
        Assert.Equal("D:\\", recurso.LastWorkingDirectory);

        Assert.Equal(1, await memoria.FlushAsync());
        Assert.Single(repositorio.Guardados);
    }

    [Fact]
    public async Task GuardarDosVecesNoCreaDosFichas()
    {
        // Es la razón de ser del guardado periódico: sobreescribir, nunca acumular.
        var (memoria, repositorio) = Crear(new ProcessDetails(null, "\"WINWORD.EXE\"", null));

        var recurso = Programa();

        memoria.Observe(recurso, Ventana());
        await memoria.FlushAsync();

        memoria.Observe(recurso, Ventana(titulo: "Otro documento - Word"));
        await memoria.FlushAsync();

        Assert.Equal(2, repositorio.Guardados.Count);
        Assert.Single(repositorio.Guardados.Distinct());
        Assert.Single(repositorio.Guardados.Select(r => r.Id).Distinct());
    }

    [Fact]
    public async Task LoYaSabidoNoSeVuelveAGuardar()
    {
        var (memoria, repositorio) = Crear(new ProcessDetails(null, "\"WINWORD.EXE\"", null));

        var recurso = Programa();

        Assert.True(memoria.Observe(recurso, Ventana()));
        Assert.False(memoria.Observe(recurso, Ventana()));

        await memoria.FlushAsync();
        Assert.Single(repositorio.Guardados);

        // Sin nada nuevo que contar, el reloj no escribe: no hay que tocar el disco cada
        // media hora para reescribir lo mismo.
        Assert.Equal(0, await memoria.FlushAsync());
    }

    [Fact]
    public void ElProcesoSoloSeLeeUnaVezMientrasSeaElMismo()
    {
        var lector = new LectorFalso(new ProcessDetails(null, "\"WINWORD.EXE\"", null));

        var memoria = new ResourceMemoryService(
            lector, new SinProyecto(), new RepositorioFalso(), NullLogger<ResourceMemoryService>.Instance);

        var recurso = Programa();

        memoria.Observe(recurso, Ventana(proceso: 100));
        memoria.Observe(recurso, Ventana(proceso: 100));
        memoria.Observe(recurso, Ventana(proceso: 100));

        Assert.Equal(1, lector.Lecturas);

        // Otro proceso es otro arranque, y con él puede haber cambiado el documento abierto.
        memoria.Observe(recurso, Ventana(proceso: 200));
        Assert.Equal(2, lector.Lecturas);
    }

    [Fact]
    public void CerrarseDejaConstanciaYPideGuardar()
    {
        var (memoria, _) = Crear(null);

        var recurso = Programa();

        Assert.True(memoria.NoteClosed(recurso));
        Assert.NotNull(recurso.LastClosedAt);
        Assert.Equal(1, memoria.PendingCount);
    }

    [Fact]
    public void LoQueNoOlvidaNadaAlCerrarseNoSeVigila()
    {
        // Una página guarda su dirección y una carpeta su ruta: no hay nada que aprender.
        var (memoria, _) = Crear(new ProcessDetails(null, "algo", null));

        var pagina = new WorkspaceResource { ResourceType = ResourceType.WebPage, Url = "https://a.b" };

        Assert.False(memoria.Observe(pagina, Ventana()));
        Assert.False(memoria.NoteClosed(pagina));
        Assert.Equal(0, memoria.PendingCount);
    }

    [Fact]
    public void SiElProcesoNoSeDejaLeerSeSigueSinEseDato()
    {
        var (memoria, _) = Crear(datos: null);

        var recurso = Programa();

        // La ventana sí aporta título y proceso, así que hay algo que anotar aunque la
        // lectura del proceso falle. Lo que no puede pasar es que se rompa nada.
        Assert.True(memoria.Observe(recurso, Ventana()));
        Assert.Null(recurso.LastCommandLine);
    }

    [Fact]
    public void SiElUsuarioPusoSusArgumentosNoSePisan()
    {
        var (memoria, _) = Crear(new ProcessDetails(null, "\"WINWORD.EXE\" /observado", null));

        var recurso = Programa();
        recurso.Arguments = "/loQuePusoElUsuario";

        memoria.Observe(recurso, Ventana());

        Assert.Equal("/loQuePusoElUsuario", recurso.Arguments);
        Assert.Equal("\"WINWORD.EXE\" /observado", recurso.LastCommandLine);
    }

    // ------------------------------------------------------------------- Dobles

    /// <summary>Lo normal: casi ningún programa dice qué proyecto tiene abierto.</summary>
    private sealed class SinProyecto : IWorkspaceHintReader
    {
        public string? LaunchArgumentFor(WindowReference window) => null;
    }

    private sealed class ConProyecto(string argumento) : IWorkspaceHintReader
    {
        public string? LaunchArgumentFor(WindowReference window) => argumento;
    }

    [Fact]
    public void ElProyectoDelEditorMandaSobreLaLineaDelProceso()
    {
        // Visual Studio Code abre todas sus ventanas desde el mismo proceso: preguntarle con
        // qué arrancó devuelve «-n» para los cinco proyectos que tengas abiertos. Lo que sí
        // distingue una ventana de otra tiene que ganar.
        var memoria = new ResourceMemoryService(
            new LectorFalso(new ProcessDetails(null, "\"Code.exe\" -n", null)),
            new ConProyecto("\"D:\\ERP-DEEP\""),
            new RepositorioFalso(),
            NullLogger<ResourceMemoryService>.Instance);

        var recurso = Programa();
        recurso.ExecutablePath = "C:\\Code.exe";

        memoria.Observe(recurso, Ventana());

        Assert.Equal("\"C:\\Code.exe\" \"D:\\ERP-DEEP\"", recurso.LastCommandLine);
        Assert.Equal("\"D:\\ERP-DEEP\"", CommandLineText.ArgumentsOf(recurso.LastCommandLine));
    }

    private sealed class LectorFalso(ProcessDetails? datos) : IProcessDetailsReader
    {
        public int Lecturas { get; private set; }

        public ProcessDetails? Read(int processId)
        {
            Lecturas++;
            return datos;
        }
    }

    private sealed class RepositorioFalso : ITreeRepository
    {
        public List<WorkspaceResource> Guardados { get; } = [];

        public Task UpdateResourceAsync(
            WorkspaceResource resource, CancellationToken cancellationToken = default)
        {
            Guardados.Add(resource);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<WorkspaceNode>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<WorkspaceNode>>([]);

        public Task AddAsync(WorkspaceNode node, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task UpdateAsync(WorkspaceNode node, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task DeleteAsync(Guid nodeId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task ApplyMovesAsync(
            IReadOnlyCollection<NodePlacement> placements, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task SetExpandedAsync(
            Guid nodeId, bool isExpanded, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public Task RenameAsync(
            Guid nodeId, string customName, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}
