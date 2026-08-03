using Microsoft.Extensions.Hosting;

namespace CMPROYECTOSDESK.App.Composition;

/// <summary>
/// Ciclo de vida vacío para el anfitrión genérico. El de serie es el de consola y deja en
/// el registro mensajes como «Press Ctrl+C to shut down», que en una aplicación de bandeja
/// no significan nada: aquí quien manda sobre el apagado es <see cref="App.OnExit"/>.
/// </summary>
internal sealed class DesktopHostLifetime : IHostLifetime
{
    public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
