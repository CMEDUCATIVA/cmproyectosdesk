using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Escáner de ventanas contra el escritorio real (§16, §29).
///
/// Son pruebas de integración: se ejecutan sobre las ventanas que haya abiertas en la
/// máquina, así que no pueden afirmar cuántas hay. Lo que sí pueden —y es lo que importa—
/// es comprobar que lo devuelto cumple las reglas de filtrado: nada invisible, nada sin
/// título, nada del propio shell.
/// </summary>
public class WindowScannerTests
{
    private static WindowScannerService CreateScanner() =>
        new(new MonitorService(NullLogger<MonitorService>.Instance),
            NullLogger<WindowScannerService>.Instance);

    [Fact]
    public void Escaneo_DevuelveVentanasConDatosCoherentes()
    {
        var windows = CreateScanner().GetWindows();

        foreach (var window in windows)
        {
            Assert.NotEqual(nint.Zero, window.Handle);
            Assert.False(string.IsNullOrWhiteSpace(window.Title), "Una ventana sin título no debe listarse.");
            Assert.True(window.IsVisible, "Una ventana invisible no debe listarse.");
            Assert.True(window.ProcessId > 0);
        }
    }

    [Fact]
    public void Escaneo_ExcluyeLasVentanasDelShell()
    {
        var windows = CreateScanner().GetWindows();

        // La barra de tareas y el escritorio existen siempre, y nunca deben aparecer.
        Assert.DoesNotContain(windows, w => w.ClassName == "Shell_TrayWnd");
        Assert.DoesNotContain(windows, w => w.ClassName == "Progman");
        Assert.DoesNotContain(windows, w => w.ClassName == "WorkerW");
    }

    [Fact]
    public void Escaneo_DevuelveLasVentanasEnOrdenDeProfundidad()
    {
        var windows = CreateScanner().GetWindows();

        // El orden Z se usa para elegir la ventana correcta cuando hay varias candidatas.
        for (var i = 0; i < windows.Count; i++)
        {
            Assert.Equal(i, windows[i].ZOrder);
        }
    }

    [Fact]
    public void Describir_UnHandleInvalido_DevuelveNulo()
    {
        Assert.Null(CreateScanner().Describe(nint.Zero));
        Assert.Null(CreateScanner().Describe(new nint(123456789)));
    }

    [Fact]
    public void ControlDeVentanas_NoFallaConHandlesInvalidos()
    {
        var control = new WindowControlService(
            new MonitorService(NullLogger<MonitorService>.Instance),
            NullLogger<WindowControlService>.Instance);

        // Ninguna operación sobre un handle muerto debe lanzar: el recurso puede haberse
        // cerrado justo antes de pulsar el botón (§10).
        Assert.False(control.Exists(nint.Zero));
        Assert.False(control.IsMinimized(nint.Zero));
        Assert.False(control.BringToFront(nint.Zero));
        Assert.False(control.Minimize(nint.Zero));
        Assert.Null(control.CaptureLayout(nint.Zero));
    }

    [Fact]
    public async Task CerrarUnaVentanaInexistente_SeInformaSinError()
    {
        var control = new WindowControlService(
            new MonitorService(NullLogger<MonitorService>.Instance),
            NullLogger<WindowControlService>.Instance);

        var outcome = await control.CloseGracefullyAsync(nint.Zero, TimeSpan.FromMilliseconds(200));

        Assert.Equal(CMPROYECTOSDESK.Application.Abstractions.CloseOutcome.AlreadyGone, outcome);
    }
}
