namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>
/// Lee de un proceso vivo lo que no se puede saber una vez ha muerto.
///
/// Es la pieza que permite que un programa vinculado sobreviva a su cierre: mientras existe
/// se le pregunta con qué está arrancado, y eso se guarda. Después ya no hay a quién
/// preguntar, y sin esto el panel solo podría volver a lanzar el programa vacío.
/// </summary>
public interface IProcessDetailsReader
{
    /// <summary>
    /// Lo que se puede averiguar del proceso, o <c>null</c> si no se dejó.
    ///
    /// Devolver <c>null</c> es normal, no excepcional: procesos protegidos, procesos con más
    /// privilegios que CMPROYECTOSDESK y procesos que mueren entre la pregunta y la respuesta. Quien
    /// llama tiene que seguir funcionando sin este dato.
    /// </summary>
    ProcessDetails? Read(int processId);
}

/// <summary>
/// Lo observado de un proceso. Cada campo puede faltar por separado: se lee lo que se deja
/// leer, y lo que no, se queda vacío en vez de invalidar el resto.
/// </summary>
/// <param name="ExecutablePath">Ruta del ejecutable.</param>
/// <param name="CommandLine">Orden completa, ejecutable incluido, tal cual la recibió.</param>
/// <param name="WorkingDirectory">Carpeta desde la que trabaja.</param>
public sealed record ProcessDetails(
    string? ExecutablePath,
    string? CommandLine,
    string? WorkingDirectory);
