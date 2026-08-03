namespace CMPROYECTOSDESK.Application.Abstractions;

/// <summary>Arranque automático con la sesión de Windows (§24).</summary>
public interface IStartupRegistration
{
    /// <summary>CMPROYECTOSDESK está registrado para arrancar con Windows.</summary>
    bool IsRegistered();

    /// <summary>
    /// Activa o desactiva el arranque automático. Devuelve <c>false</c> si Windows no lo
    /// permitió, en cuyo caso la casilla de los ajustes debe volver a su estado real en vez
    /// de mentir al usuario.
    /// </summary>
    bool SetRegistered(bool enabled);
}
