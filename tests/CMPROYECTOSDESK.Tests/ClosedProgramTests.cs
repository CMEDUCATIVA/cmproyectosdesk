using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Qué se dice de un programa vinculado cuando ya no tiene ventana.
///
/// Decía «se perdió el vínculo» y lo pintaba en rojo por el mero hecho de venir de una
/// ventana, aunque su ejecutable siguiera intacto y un clic bastara para volver a abrirlo.
/// Eso era mentirle al usuario sobre lo que el panel puede hacer, y estas pruebas fijan las
/// tres respuestas que ahora se distinguen: cerrado, no encontrado y vínculo perdido.
/// </summary>
public class ClosedProgramTests
{
    private static ResourceStateService Servicio(bool destinoExiste, OpenResourceMatch? encontrada) =>
        new(
            new MatcherFalso(encontrada),
            new LocalizadorFalso(destinoExiste, encontrada),
            new VentanasFalsas(),
            NullLogger<ResourceStateService>.Instance);

    private static WorkspaceResource Programa(string? ruta) => new()
    {
        ResourceType = ResourceType.OpenWindow,
        Path = ruta,
        ExecutablePath = ruta,
        LastKnownWindowHandle = 12345,
        LastKnownProcessName = "WINWORD",
    };

    [Fact]
    public void UnProgramaCerradoConSuEjecutableIntactoEstaCerradoNoRoto()
    {
        var estado = Servicio(destinoExiste: true, encontrada: null)
            .Evaluate(Programa("C:\\Archivos\\WINWORD.EXE"));

        Assert.Equal(ResourceState.Closed, estado.State);
    }

    [Fact]
    public void SiElEjecutableYaNoEstaEsNoEncontrado()
    {
        var estado = Servicio(destinoExiste: false, encontrada: null)
            .Evaluate(Programa("C:\\Archivos\\WINWORD.EXE"));

        Assert.Equal(ResourceState.NotFound, estado.State);
    }

    [Fact]
    public void SinEjecutableGuardadoSiEsUnVinculoPerdido()
    {
        // El caso real: procesos protegidos de los que Windows no deja leer la ruta. No es
        // que haya desaparecido nada, es que no hay con qué volver a abrirlo.
        var estado = Servicio(destinoExiste: false, encontrada: null).Evaluate(Programa(null));

        Assert.Equal(ResourceState.Unlinked, estado.State);
    }

    [Fact]
    public void ConVentanaALaVistaSigueDiciendoAbierto()
    {
        var ventana = new OpenResourceMatch
        {
            WindowHandle = 99,
            ProcessId = 7,
            Confidence = MatchConfidence.Exact,
        };

        var estado = Servicio(destinoExiste: true, encontrada: ventana)
            .Evaluate(Programa("C:\\Archivos\\WINWORD.EXE"));

        Assert.Equal(ResourceState.Active, estado.State);
    }

    // ------------------------------------------------------------------- Dobles

    private sealed class MatcherFalso(OpenResourceMatch? resultado) : IWindowMatcher
    {
        public OpenResourceMatch? Match(
            WorkspaceResource resource, IReadOnlyList<WindowReference>? windows = null) => resultado;
    }

    private sealed class LocalizadorFalso(bool existe, OpenResourceMatch? resultado) : IOpenResourceLocator
    {
        public Task<OpenResourceMatch?> FindAsync(
            WorkspaceResource resource, CancellationToken cancellationToken = default) =>
            Task.FromResult(resultado);

        public bool TargetExists(WorkspaceResource resource) => existe;
    }

    private sealed class VentanasFalsas : IWindowController
    {
        public bool Exists(nint windowHandle) => true;

        public bool IsMinimized(nint windowHandle) => false;

        public bool BringToFront(nint windowHandle) => true;

        public bool Minimize(nint windowHandle) => true;

        public Task<CloseOutcome> CloseGracefullyAsync(
            nint windowHandle, TimeSpan timeout, CancellationToken cancellationToken = default) =>
            Task.FromResult(CloseOutcome.Closed);

        public bool ForceClose(int processId) => true;

        public WindowLayout? CaptureLayout(nint windowHandle) => null;

        public bool ApplyLayout(nint windowHandle, WindowLayout layout, double currentDpiScale) => true;
    }
}
