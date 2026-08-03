using System.IO;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;

namespace CMPROYECTOSDESK.App.Services;

/// <summary>Usuario y contraseña de la autenticación del servidor.</summary>
public readonly record struct ServerCredential(string User, string Password);

/// <summary>
/// Guarda la contraseña que pide el **servidor** —la anterior a la del entorno— para no
/// tener que escribirla cada vez.
///
/// Hay que decirlo claro porque es la única contraseña que CMPROYECTOSDESK llega a
/// almacenar: la del entorno no se guarda nunca, de esa solo queda una cookie de sesión.
/// Esta se guarda porque el navegador incrustado no la conserva entre aperturas, y sin
/// esto el usuario tendría que escribirla en cada acceso.
///
/// Se cifra con DPAPI en ámbito de usuario: el archivo solo se puede descifrar desde esta
/// cuenta de Windows y en este equipo. Copiarlo a otro sitio no sirve de nada. Aun así, el
/// usuario decide: solo se guarda si marca la casilla, y cerrar sesión lo borra.
/// </summary>
public sealed class ServerCredentialStore
{
    /// <summary>
    /// Etiqueta que se mezcla en el cifrado. No es un secreto —está a la vista en el
    /// código—; sirve para que el dato solo se pueda descifrar pidiéndolo con el mismo
    /// propósito, no reutilizando el archivo desde otro contexto.
    /// </summary>
    private static readonly byte[] Purpose = Encoding.UTF8.GetBytes("CMPROYECTOSDESK.servidor.v1");

    private readonly string _file;
    private readonly ILogger<ServerCredentialStore> _logger;

    public ServerCredentialStore(
        EnvironmentSessionService session, ILogger<ServerCredentialStore> logger)
    {
        // Vive dentro de la carpeta de sesión: así «cerrar sesión», que borra esa carpeta,
        // se lleva también esto por delante sin tener que acordarse de ello.
        _file = Path.Combine(session.UserDataFolder, "servidor.dat");
        _logger = logger;
    }

    /// <summary>
    /// Credenciales guardadas para ese servidor, o <c>null</c> si no hay ninguna, son de
    /// otro servidor o el archivo ya no se puede descifrar.
    /// </summary>
    public ServerCredential? Load(string origin)
    {
        if (!File.Exists(_file))
        {
            return null;
        }

        try
        {
            var plain = ProtectedData.Unprotect(
                File.ReadAllBytes(_file), Purpose, DataProtectionScope.CurrentUser);

            var parts = Encoding.UTF8.GetString(plain).Split('\n');

            if (parts.Length != 3
                || !string.Equals(parts[0], origin, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            return new ServerCredential(parts[1], parts[2]);
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo leer la contraseña guardada del servidor.");
            return null;
        }
    }

    public void Save(string origin, ServerCredential credential)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);

            var plain = Encoding.UTF8.GetBytes(
                $"{origin}\n{credential.User}\n{credential.Password}");

            File.WriteAllBytes(
                _file, ProtectedData.Protect(plain, Purpose, DataProtectionScope.CurrentUser));

            _logger.LogInformation("Contraseña del servidor guardada, cifrada para este usuario.");
        }
        catch (Exception ex) when (ex is CryptographicException or IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo guardar la contraseña del servidor.");
        }
    }

    public void Clear()
    {
        try
        {
            if (File.Exists(_file))
            {
                File.Delete(_file);
                _logger.LogInformation("Contraseña del servidor borrada.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "No se pudo borrar la contraseña del servidor.");
        }
    }
}
