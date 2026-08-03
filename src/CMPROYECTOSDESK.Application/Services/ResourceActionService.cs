using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Acciones del botón inteligente de cada recurso (§11) y el cierre seguro (§20).
///
/// La acción que corresponde no la elige la interfaz: la decide el estado real del recurso
/// en el momento de pulsar. Así el botón nunca puede ofrecer «restaurar» algo que ya está
/// cerrado ni «minimizar» algo que no tiene ventana.
/// </summary>
public sealed class ResourceActionService
{
    private readonly ResourceStateService _states;
    private readonly IResourceLauncher _launcher;
    private readonly IWindowController _windows;
    private readonly ISettingsService _settings;
    private readonly ILogger<ResourceActionService> _logger;

    public ResourceActionService(
        ResourceStateService states,
        IResourceLauncher launcher,
        IWindowController windows,
        ISettingsService settings,
        ILogger<ResourceActionService> logger)
    {
        _states = states;
        _launcher = launcher;
        _windows = windows;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Qué hará el botón principal si se pulsa ahora mismo (§11).</summary>
    public static ResourceAction ActionFor(ResourceState state) => state switch
    {
        ResourceState.Active => ResourceAction.Minimize,
        ResourceState.Minimized => ResourceAction.Restore,
        ResourceState.NotFound => ResourceAction.Repair,
        ResourceState.Opening or ResourceState.Closing => ResourceAction.None,
        _ => ResourceAction.Open,
    };

    /// <summary>Ejecuta la acción que corresponda al estado actual del recurso.</summary>
    public async Task<ActionResult> ToggleAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var status = _states.Evaluate(resource);

        return status.State switch
        {
            ResourceState.Active when status.Window is { } window =>
                Minimize(window),

            ResourceState.Minimized when status.Window is { } window =>
                Restore(window),

            ResourceState.NotFound =>
                new ActionResult(ResourceAction.Repair, false, "El destino ya no existe."),

            _ => await OpenAsync(resource, cancellationToken).ConfigureAwait(false),
        };
    }

    /// <summary>Trae el recurso al frente, abriéndolo si hace falta (§12, activación de rama).</summary>
    public async Task<ActionResult> ActivateAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var status = _states.Evaluate(resource);

        if (status.Window is { } window && status.IsOpen)
        {
            // Ya está abierto: se restaura y se trae al frente, sin abrir otra copia.
            return Restore(window);
        }

        if (status.State == ResourceState.NotFound)
        {
            return new ActionResult(ResourceAction.Repair, false, "El destino ya no existe.");
        }

        return await OpenAsync(resource, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Minimiza el recurso si tiene ventana. No cierra nada.</summary>
    public ActionResult Minimize(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var status = _states.Evaluate(resource);

        return status.Window is { } window
            ? Minimize(window)
            : new ActionResult(ResourceAction.Minimize, false, "No hay ninguna ventana abierta.");
    }

    /// <summary>
    /// Pide el cierre normal del recurso (§20). Nunca mata el proceso: si la aplicación
    /// pregunta si guardar los cambios, el usuario responde y CMPROYECTOSDESK espera.
    /// </summary>
    public async Task<CloseReport> CloseAsync(
        WorkspaceResource resource, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var status = _states.Evaluate(resource);

        if (status.Window is not { } window)
        {
            return new CloseReport(CloseOutcome.AlreadyGone, null, null);
        }

        var timeout = TimeSpan.FromSeconds(Math.Clamp(
            _settings.Current.GracefulCloseTimeoutSeconds, 1, 120));

        var outcome = await _windows
            .CloseGracefullyAsync(window.WindowHandle, timeout, cancellationToken)
            .ConfigureAwait(false);

        if (outcome == CloseOutcome.Closed)
        {
            resource.LastClosedAt = DateTimeOffset.Now;

            // Se conservan los datos de la última ventana: son la pista con la que se
            // volverá a encontrar cuando el usuario reabra el recurso (§10).
            _logger.LogInformation("Recurso cerrado correctamente.");
        }

        return new CloseReport(outcome, window.ProcessId, window.WindowTitle);
    }

    /// <summary>
    /// Cierre forzado. Solo se permite si el usuario lo ha habilitado en los ajustes y ha
    /// confirmado la acción concreta; por defecto está desactivado (§20).
    /// </summary>
    public bool ForceClose(int processId)
    {
        if (!_settings.Current.AllowForceClose)
        {
            _logger.LogWarning("Se pidió un cierre forzado con la opción desactivada; se ignora.");
            return false;
        }

        return _windows.ForceClose(processId);
    }

    private async Task<ActionResult> OpenAsync(
        WorkspaceResource resource, CancellationToken cancellationToken)
    {
        var result = await _launcher
            .LaunchAsync(resource, LaunchOptions.Default, cancellationToken)
            .ConfigureAwait(false);

        if (result.Succeeded)
        {
            resource.LastOpenedAt = DateTimeOffset.Now;
            resource.LastKnownProcessId = result.ProcessId ?? resource.LastKnownProcessId;
            resource.LastKnownWindowHandle = result.WindowHandle ?? resource.LastKnownWindowHandle;
        }

        // Si no hubo que abrir nada —la ventana ya estaba y solo hubo que ir a ella— se dice
        // así: el panel enseña «al frente» en vez de «abriendo», que es lo que ha pasado.
        var action = result.Outcome == LaunchOutcome.BroughtToFront
            ? ResourceAction.Restore
            : ResourceAction.Open;

        return new ActionResult(action, result.Succeeded, result.Message);
    }

    private ActionResult Minimize(OpenResourceMatch window)
    {
        var ok = _windows.Minimize(window.WindowHandle);

        return new ActionResult(
            ResourceAction.Minimize,
            ok,
            ok ? null : "Windows no permitió minimizar esta ventana.");
    }

    private ActionResult Restore(OpenResourceMatch window)
    {
        var ok = _windows.BringToFront(window.WindowHandle);

        return new ActionResult(
            ResourceAction.Restore,
            ok,

            // El caso típico: la ventana pertenece a un programa ejecutado como
            // administrador y CMPROYECTOSDESK no lo está (§restricción conocida).
            ok ? null : "Windows no permitió traer esta ventana al frente. Puede pertenecer a un programa ejecutado como administrador.");
    }
}

/// <summary>Acción que corresponde al estado actual (§11).</summary>
public enum ResourceAction
{
    None,
    Open,
    Restore,
    Minimize,
    Close,
    Repair,
}

/// <summary>Resultado de una acción sobre un recurso.</summary>
public readonly record struct ActionResult(ResourceAction Action, bool Succeeded, string? Message);

/// <summary>Resultado de un intento de cierre (§20).</summary>
public readonly record struct CloseReport(CloseOutcome Outcome, int? ProcessId, string? WindowTitle)
{
    public bool NeedsAttention => Outcome == CloseOutcome.StillOpen;
}
