using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Services;

/// <summary>
/// Prepara el árbol al arrancar.
///
/// Hace dos cosas distintas y conviene no confundirlas:
///
/// • **Garantiza las tres columnas del tablero.** Se comprueba en cada arranque, no solo
///   la primera vez: si el usuario ya tenía datos de una versión anterior, o si alguna se
///   perdiera, vuelven a estar. Se identifican por un identificador fijo y conocido, no
///   por su nombre, porque el usuario puede renombrarlas.
///
/// • **Crea una estructura de ejemplo** la primera vez, y solo si el árbol está vacío del
///   todo. Son ramas vacías, no recursos inventados: un panel que arrancara con rutas
///   falsas sería peor que uno vacío.
/// </summary>
public sealed class SampleTreeSeeder
{
    /// <summary>
    /// Identificadores fijos de las columnas. Son constantes del programa, no datos: por
    /// eso están escritos aquí y no se generan al azar.
    /// </summary>
    public static readonly Guid NuevoId = new("11111111-0000-4000-8000-000000000001");

    public static readonly Guid EnProcesoId = new("11111111-0000-4000-8000-000000000002");

    public static readonly Guid CompletadoId = new("11111111-0000-4000-8000-000000000003");

    /// <summary>Raíz del entorno común de datos, de donde cuelgan los menús de CMPROYECTOSBIM.</summary>
    public static readonly Guid EntornoComunId = new("11111111-0000-4000-8000-000000000010");

    /// <summary>La tarjeta del kanban, que envuelve a las tres columnas.</summary>
    public static readonly Guid KanbanId = new("11111111-0000-4000-8000-000000000020");

    private readonly TreeManagementService _tree;
    private readonly Abstractions.ISettingsService _settings;
    private readonly ILogger<SampleTreeSeeder> _logger;

    public SampleTreeSeeder(
        TreeManagementService tree,
        Abstractions.ISettingsService settings,
        ILogger<SampleTreeSeeder> logger)
    {
        _tree = tree;
        _settings = settings;
        _logger = logger;
    }

    /// <summary>Devuelve <c>true</c> si ha creado la estructura de ejemplo.</summary>
    public async Task<bool> SeedIfEmptyAsync(CancellationToken cancellationToken = default)
    {
        await _tree.ReloadAsync(cancellationToken).ConfigureAwait(false);

        var eraVacio = _tree.Current.Count == 0;

        await EnsureBoardColumnsAsync(cancellationToken).ConfigureAwait(false);

        if (!eraVacio)
        {
            return false;
        }

        _logger.LogInformation("Primera ejecución: se crea la estructura de ejemplo.");

        var bim = await _tree.CreateBranchAsync(null, "IMPLEMENTACIÓN BIM", cancellationToken)
            .ConfigureAwait(false);

        if (bim is not null)
        {
            var divinfra = await _tree.CreateBranchAsync(bim.Id, "DIVINFRA", cancellationToken)
                .ConfigureAwait(false);

            if (divinfra is not null)
            {
                var requisitos = await _tree
                    .CreateBranchAsync(divinfra.Id, "REQUISITOS DE INFORMACIÓN", cancellationToken)
                    .ConfigureAwait(false);

                if (requisitos is not null)
                {
                    var oir = await _tree.CreateBranchAsync(requisitos.Id, "OIR", cancellationToken)
                        .ConfigureAwait(false);

                    if (oir is not null)
                    {
                        await _tree.CreateBranchAsync(oir.Id, "INVESTIGACIÓN", cancellationToken)
                            .ConfigureAwait(false);
                    }

                    await _tree.SetExpandedAsync(requisitos.Id, false, cancellationToken)
                        .ConfigureAwait(false);
                }
            }
        }

        await _tree.ReloadAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    /// <summary>
    /// Crea las columnas que falten. Es idempotente: si ya están, no toca nada, y respeta
    /// el nombre y la posición que el usuario les haya dado.
    /// </summary>
    private async Task EnsureBoardColumnsAsync(CancellationToken cancellationToken)
    {
        var fijos = new (Guid Id, string Nombre, int Orden, NodeRole Papel)[]
        {
            // El entorno común va el primero de todos —orden negativo— porque es la puerta de
            // entrada al resto. El kanban va el último, con un orden alto: es el final del
            // recorrido y además crece según le vas soltando cosas, así que abajo estorba
            // menos que en medio.
            (EntornoComunId, "ENTORNO COMÚN DE DATOS", -400, NodeRole.EnvironmentRoot),
            (KanbanId, "KANBAN", 1_000_000, NodeRole.BoardGroup),
            (NuevoId, "Nuevo", 100, NodeRole.BoardColumn),
            (EnProcesoId, "En proceso", 200, NodeRole.BoardColumn),
            (CompletadoId, "Completado", 300, NodeRole.BoardColumn),
        };

        var creadas = 0;

        foreach (var (id, nombre, orden, papel) in fijos)
        {
            if (_tree.Current.Find(id) is not null)
            {
                continue;
            }

            // Las columnas cuelgan de la tarjeta del kanban; los demás nodos de sistema van
            // en el nivel principal.
            var padre = papel == NodeRole.BoardColumn ? KanbanId : (Guid?)null;

            await _tree.CreateSystemBranchAsync(id, nombre, orden, papel, padre, cancellationToken)
                .ConfigureAwait(false);

            creadas++;
        }

        // La relectura va **antes** de recoger las columnas sueltas, y ese orden importa: la
        // tarjeta del kanban puede acabar de crearse en este mismo arranque, y sin releer no
        // estaría en la fotografía, así que las columnas no encontrarían dónde meterse.
        if (creadas > 0)
        {
            await _tree.ReloadAsync(cancellationToken).ConfigureAwait(false);
            _logger.LogInformation("Nodos de sistema restaurados: {Count}.", creadas);
        }

        await AdoptLooseBoardColumnsAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Mete dentro de la tarjeta las columnas que quedaran sueltas en el nivel principal.
    ///
    /// Hace falta para los paneles que ya existían antes de que el kanban tuviera tarjeta: en
    /// ellos las tres columnas son raíces, y sin esto seguirían apareciendo sueltas entre las
    /// carpetas del usuario. Es idempotente: si ya están dentro, no toca nada.
    /// </summary>
    private async Task AdoptLooseBoardColumnsAsync(CancellationToken cancellationToken)
    {
        var sueltas = _tree.Current.Roots
            .Where(n => n.IsBoardColumn)
            .ToList();

        if (sueltas.Count == 0)
        {
            return;
        }

        foreach (var columna in sueltas)
        {
            await _tree.AdoptAsync(columna.Id, KanbanId, cancellationToken).ConfigureAwait(false);
        }

        await _tree.ReloadAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "{Count} columnas del tablero se han recogido dentro del kanban.", sueltas.Count);
    }

    /// <summary>
    /// Rehace los módulos del entorno con los leídos del menú lateral del proyecto.
    ///
    /// Reemplaza lo que hubiera, así que es también la vía para cambiar de proyecto. No
    /// existe una versión que se los invente: los módulos activos de un proyecto solo se
    /// saben mirando su menú, y crear una lista aproximada llenaría el panel de enlaces que
    /// no corresponden. Con la lista vacía no se toca nada.
    ///
    /// Devuelve cuántos se han creado.
    /// </summary>
    public async Task<int> RebuildEnvironmentModulesAsync(
        IReadOnlyList<EnvironmentModuleLink> modules,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(modules);

        if (_tree.Current.Find(EntornoComunId) is null || modules.Count == 0)
        {
            return 0;
        }

        foreach (var hijo in _tree.Current.ChildrenOf(EntornoComunId).ToList())
        {
            await _tree.DeleteAsync(hijo.Id, cancellationToken).ConfigureAwait(false);
        }

        foreach (var module in modules)
        {
            await _tree.CreateResourceAsync(
                    EntornoComunId,
                    module.Name,
                    ResourceFactory.FromUrl(module.Url),
                    cancellationToken)
                .ConfigureAwait(false);
        }

        await _tree.ReloadAsync(cancellationToken).ConfigureAwait(false);

        _logger.LogInformation(
            "Módulos del entorno regenerados: {Count} para el proyecto {Project}.",
            modules.Count,
            _settings.Current.EnvironmentProject);

        return modules.Count;
    }
}
