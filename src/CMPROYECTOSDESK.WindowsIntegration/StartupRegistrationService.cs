using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using CMPROYECTOSDESK.Application.Abstractions;

namespace CMPROYECTOSDESK.WindowsIntegration;

/// <summary>
/// Registra CMPROYECTOSDESK para que arranque con la sesión de Windows (§24).
///
/// Se usa la clave <c>Run</c> del usuario actual y no una tarea programada ni la clave del
/// equipo: es la única vía que no exige permisos de administrador, y CMPROYECTOSDESK es una
/// herramienta personal, no un servicio del sistema. El usuario puede quitarla también
/// desde el Administrador de tareas, y esta clase lo detecta porque siempre lee el estado
/// real del registro en vez de fiarse de lo que guardó.
/// </summary>
public sealed class StartupRegistrationService : IStartupRegistration
{
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "CMPROYECTOSDESK";

    private readonly ILogger<StartupRegistrationService> _logger;

    public StartupRegistrationService(ILogger<StartupRegistrationService> logger)
    {
        _logger = logger;
    }

    public bool IsRegistered()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
            return key?.GetValue(ValueName) is string value && value.Length > 0;
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "No se pudo leer el arranque automático.");
            return false;
        }
    }

    public bool SetRegistered(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);

            if (key is null)
            {
                _logger.LogWarning("No se pudo abrir la clave de arranque del usuario.");
                return false;
            }

            if (!enabled)
            {
                key.DeleteValue(ValueName, throwOnMissingValue: false);
                _logger.LogInformation("Arranque automático desactivado.");
                return true;
            }

            var executable = GetExecutablePath();
            if (executable is null)
            {
                _logger.LogWarning("No se pudo determinar la ruta del ejecutable de CMPROYECTOSDESK.");
                return false;
            }

            // La ruta va entrecomillada: sin comillas, una ruta con espacios haría que
            // Windows intentara ejecutar el primer fragmento como si fuera el programa.
            key.SetValue(ValueName, $"\"{executable}\"", RegistryValueKind.String);

            _logger.LogInformation("Arranque automático activado: {Path}", executable);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "No se pudo cambiar el arranque automático.");
            return false;
        }
    }

    /// <summary>
    /// Ruta del ejecutable real. Se consulta al proceso y no al ensamblado porque en una
    /// publicación de archivo único el ensamblado vive en una carpeta temporal.
    /// </summary>
    private static string? GetExecutablePath()
    {
        using var process = Process.GetCurrentProcess();
        var path = process.MainModule?.FileName;

        return string.IsNullOrWhiteSpace(path) ? null : path;
    }
}
