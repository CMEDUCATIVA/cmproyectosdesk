using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Almacén de ajustes en memoria con los valores por defecto. Se usa mientras la capa de
/// persistencia no está en juego (Fase 0 y 1) y en las pruebas; en la Fase 2 el contenedor
/// registra en su lugar la implementación respaldada por SQLite.
/// </summary>
public sealed class InMemorySettingsService : ISettingsService
{
    public ApplicationSettings Current { get; private set; } = new();

    public event EventHandler<ApplicationSettings>? SettingsChanged;

    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Current = settings;
        SettingsChanged?.Invoke(this, settings);
        return Task.CompletedTask;
    }
}
