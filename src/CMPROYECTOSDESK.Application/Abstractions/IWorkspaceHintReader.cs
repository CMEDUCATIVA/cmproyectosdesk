using CMPROYECTOSDESK.Domain;

namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Averigua qué proyecto tiene abierto una ventana cuando su programa no lo dice en la línea
/// de órdenes.
///
/// Existe por un caso muy concreto y muy común: los editores que abren todas sus ventanas
/// desde un mismo proceso. Ahí la línea de órdenes es la misma para todas —en Visual Studio
/// Code, literalmente <c>Code.exe -n</c>— y no distingue un proyecto de otro. Guardarla no
/// sirve de nada: al reabrir saldría una ventana vacía.
/// </summary>
public interface IWorkspaceHintReader
{
    /// <summary>
    /// Lo que habría que pasarle al programa para que vuelva a abrir ese proyecto, o
    /// <c>null</c> si no se puede saber —que es lo normal para casi cualquier programa—.
    /// </summary>
    string? LaunchArgumentFor(WindowReference window);
}
