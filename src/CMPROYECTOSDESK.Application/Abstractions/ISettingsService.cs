using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Lee y guarda las preferencias del usuario (§21, tabla Settings).</summary>
public interface ISettingsService
{
    /// <summary>Ajustes en memoria. Siempre disponibles, con valores por defecto si no hay nada guardado.</summary>
    ApplicationSettings Current { get; }

    /// <summary>Se dispara tras guardar, para que la interfaz y los servicios se reconfiguren.</summary>
    event EventHandler<ApplicationSettings>? SettingsChanged;

    /// <summary>Carga los ajustes del almacén persistente.</summary>
    Task LoadAsync(CancellationToken cancellationToken = default);

    /// <summary>Guarda los ajustes indicados y notifica el cambio.</summary>
    Task SaveAsync(ApplicationSettings settings, CancellationToken cancellationToken = default);
}
