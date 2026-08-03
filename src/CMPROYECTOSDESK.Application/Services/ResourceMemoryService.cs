using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Memoria de los programas vinculados: aprende de ellos mientras viven y lo guarda para
/// cuando ya no estén.
///
/// El problema que resuelve es concreto. Al vincular la ventana de un programa se guardaba
/// su ejecutable y poco más, así que al cerrarse el panel podía volver a lanzar el programa
/// pero no el trabajo que había dentro: con qué documento estaba arrancado solo se le puede
/// preguntar al proceso mientras existe.
///
/// De ahí las dos mitades de esta clase:
///
/// • **Observar** — cada vez que el panel comprueba estados y encuentra un programa vivo,
///   aquí se anota lo que se ve. Es en memoria y sale gratis.
/// • **Guardar** — lo anotado baja a disco en dos momentos: en cuanto un programa se cierra
///   (que es cuando el dato pasa a ser insustituible) y cada cierto tiempo por si el panel
///   no llega a enterarse de ese cierre —un cuelgue, un corte de luz, un proceso matado—.
///
/// Siempre sobre la misma fila. Un recurso, una fila: se sobreescribe, no se acumula.
///
/// Solo se ocupa de las ventanas de programa vinculadas. Una página web ya guarda su
/// dirección y una carpeta su ruta: esas no olvidan nada al cerrarse.
/// </summary>
public sealed class ResourceMemoryService
{
    private readonly IProcessDetailsReader _processes;
    private readonly IWorkspaceHintReader _workspaces;
    private readonly ITreeRepository _repository;
    private readonly ILogger<ResourceMemoryService> _logger;

    /// <summary>
    /// Lo observado y todavía sin escribir, por recurso. Se guarda el recurso entero y no
    /// solo su identificador porque el guardado ocurre después, cuando el árbol puede haber
    /// cambiado de manos.
    /// </summary>
    private readonly Dictionary<Guid, WorkspaceResource> _pending = [];

    /// <summary>
    /// Proceso al que se le leyó la línea de órdenes por última vez, por recurso.
    ///
    /// Leerla obliga a rebuscar en la memoria del otro proceso. Mientras siga siendo el
    /// mismo proceso, el dato no puede haber cambiado —una orden de arranque no se reescribe
    /// sola—, así que se lee una vez y no en cada comprobación de estado.
    /// </summary>
    private readonly Dictionary<Guid, int> _readFrom = [];

    private readonly object _lock = new();

    public ResourceMemoryService(
        IProcessDetailsReader processes,
        IWorkspaceHintReader workspaces,
        ITreeRepository repository,
        ILogger<ResourceMemoryService> logger)
    {
        _processes = processes;
        _workspaces = workspaces;
        _repository = repository;
        _logger = logger;
    }

    /// <summary>Recursos con algo aprendido pendiente de bajar a disco.</summary>
    public int PendingCount
    {
        get
        {
            lock (_lock)
            {
                return _pending.Count;
            }
        }
    }

    /// <summary>
    /// Los recursos de los que hay algo que recordar: los que nacieron de una ventana de
    /// programa. Lo demás ya lleva su destino escrito.
    /// </summary>
    public static bool Remembers(WorkspaceResource? resource) =>
        resource is { ResourceType: ResourceType.OpenWindow };

    /// <summary>
    /// Anota lo que se ve de un programa que está abierto ahora mismo.
    /// </summary>
    /// <returns><c>true</c> si algo cambió respecto a lo que ya se sabía.</returns>
    public bool Observe(WorkspaceResource resource, WindowReference window)
    {
        ArgumentNullException.ThrowIfNull(resource);
        ArgumentNullException.ThrowIfNull(window);

        if (!Remembers(resource))
        {
            return false;
        }

        var changed = false;

        changed |= Adopt(resource.LastKnownWindowTitle, window.Title, v => resource.LastKnownWindowTitle = v);
        changed |= Adopt(resource.LastKnownProcessName, window.ProcessName, v => resource.LastKnownProcessName = v);

        if (resource.LastKnownProcessId != window.ProcessId)
        {
            resource.LastKnownProcessId = window.ProcessId;
            changed = true;
        }

        if (resource.LastKnownWindowHandle != window.Handle)
        {
            resource.LastKnownWindowHandle = window.Handle;
            changed = true;
        }

        if (resource.LastOpenedAt is null)
        {
            resource.LastOpenedAt = DateTimeOffset.Now;
            changed = true;
        }

        changed |= ObserveProcess(resource, window.ProcessId);
        changed |= ObserveWorkspace(resource, window);

        if (changed)
        {
            lock (_lock)
            {
                _pending[resource.Id] = resource;
            }
        }

        return changed;
    }

    /// <summary>
    /// Lee del proceso lo que la ventana no cuenta: con qué está arrancado y desde dónde.
    ///
    /// Se lee una sola vez por proceso. Si el programa se cierra y se vuelve a abrir, el
    /// identificador cambia y se lee de nuevo, que es justo cuando el documento abierto
    /// puede ser otro.
    /// </summary>
    private bool ObserveProcess(WorkspaceResource resource, int processId)
    {
        lock (_lock)
        {
            if (_readFrom.TryGetValue(resource.Id, out var already)
                && already == processId
                && resource.LastCommandLine is not null)
            {
                return false;
            }
        }

        var details = _processes.Read(processId);

        lock (_lock)
        {
            _readFrom[resource.Id] = processId;
        }

        if (details is null)
        {
            return false;
        }

        var changed = false;

        // La ruta del ejecutable solo se rellena si faltaba. Si el usuario la cambió a mano
        // para apuntar a otro sitio, mandar sobre ella sería deshacer su decisión.
        if (string.IsNullOrWhiteSpace(resource.ExecutablePath)
            && !string.IsNullOrWhiteSpace(details.ExecutablePath))
        {
            resource.ExecutablePath = details.ExecutablePath;
            resource.Path ??= details.ExecutablePath;
            changed = true;
        }

        changed |= Adopt(resource.LastCommandLine, details.CommandLine, v => resource.LastCommandLine = v);
        changed |= Adopt(
            resource.LastWorkingDirectory, details.WorkingDirectory, v => resource.LastWorkingDirectory = v);

        return changed;
    }

    /// <summary>
    /// Para los programas que abren varias ventanas desde un mismo proceso, el proyecto que
    /// tiene abierto **esta** ventana.
    ///
    /// Es el caso de los editores: preguntarle al proceso con qué arrancó devuelve lo mismo
    /// para todas sus ventanas, así que la línea de órdenes observada no distingue un
    /// proyecto de otro y reabrir daría una ventana vacía. Cuando se puede averiguar cuál es
    /// el proyecto, esa respuesta manda sobre la del proceso: es más específica y es la
    /// única de las dos que sirve para volver a lo que estabas haciendo.
    /// </summary>
    private bool ObserveWorkspace(WorkspaceResource resource, WindowReference window)
    {
        if (_workspaces.LaunchArgumentFor(window) is not { Length: > 0 } argument)
        {
            return false;
        }

        var executable = resource.ExecutablePath ?? resource.Path ?? window.ExecutablePath;

        if (string.IsNullOrWhiteSpace(executable))
        {
            return false;
        }

        // Se guarda con la forma de una línea de órdenes cualquiera, para que el resto del
        // programa no tenga que saber que este caso existe.
        var line = $"\"{executable}\" {argument}";

        return Adopt(resource.LastCommandLine, line, v => resource.LastCommandLine = v);
    }

    /// <summary>
    /// Apunta un recurso para que se guarde en la siguiente bajada a disco.
    ///
    /// Lo usa la conversión de un vínculo en un guardado: eso no es algo que se observe, es
    /// un cambio de la propia ficha, y tiene que llegar al disco por el mismo camino que todo
    /// lo demás en vez de abrirse uno propio.
    /// </summary>
    public void MarkPending(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        lock (_lock)
        {
            _pending[resource.Id] = resource;
        }
    }

    /// <summary>
    /// Anota que un programa que estaba abierto ya no lo está, y devuelve si hay que bajar
    /// algo a disco por ello.
    ///
    /// Este es el momento importante: a partir de aquí lo aprendido ya no se puede volver a
    /// preguntar, así que quien llama debe guardar en cuanto esto diga que sí.
    /// </summary>
    public bool NoteClosed(WorkspaceResource resource)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (!Remembers(resource))
        {
            return false;
        }

        resource.LastClosedAt = DateTimeOffset.Now;

        lock (_lock)
        {
            _pending[resource.Id] = resource;
            _readFrom.Remove(resource.Id);
        }

        return true;
    }

    /// <summary>
    /// Baja a disco todo lo pendiente. Devuelve cuántas filas se han reescrito.
    ///
    /// Es lo que llaman tanto el cierre de un programa como el guardado periódico: un solo
    /// camino, para que no haya dos formas distintas de guardar lo mismo.
    /// </summary>
    public async Task<int> FlushAsync(CancellationToken cancellationToken = default)
    {
        List<WorkspaceResource> batch;

        lock (_lock)
        {
            if (_pending.Count == 0)
            {
                return 0;
            }

            batch = [.. _pending.Values];
            _pending.Clear();
        }

        var saved = 0;

        foreach (var resource in batch)
        {
            try
            {
                await _repository.UpdateResourceAsync(resource, cancellationToken).ConfigureAwait(false);
                saved++;
            }
            catch (Exception ex)
            {
                // Que falle el guardado de fondo no puede tumbar nada: se vuelve a dejar
                // pendiente y el siguiente intento lo recoge.
                _logger.LogWarning(ex, "No se pudo guardar la memoria del recurso {Id}.", resource.Id);

                lock (_lock)
                {
                    _pending.TryAdd(resource.Id, resource);
                }
            }
        }

        if (saved > 0)
        {
            _logger.LogDebug("Memoria de programas guardada: {Count} recursos.", saved);
        }

        return saved;
    }

    /// <summary>Asigna si el valor nuevo aporta algo y es distinto del que había.</summary>
    private static bool Adopt(string? current, string? candidate, Action<string> assign)
    {
        if (string.IsNullOrWhiteSpace(candidate) || string.Equals(current, candidate, StringComparison.Ordinal))
        {
            return false;
        }

        assign(candidate);
        return true;
    }
}
