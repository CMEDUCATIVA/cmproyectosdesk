namespace VinTree.Application;

/// <summary>
/// Rutas locales de la aplicación. Todo lo que VinTree escribe vive bajo
/// <c>%LOCALAPPDATA%\VinTree</c>, nunca junto al ejecutable: así funciona igual
/// instalado en Archivos de programa que ejecutado en modo portable.
/// </summary>
public static class VinTreePaths
{
    /// <summary>Carpeta raíz de datos del usuario. Se crea si no existe.</summary>
    public static string DataDirectory { get; } = EnsureDirectory(
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "VinTree"));

    /// <summary>Carpeta de registros con rotación diaria.</summary>
    public static string LogDirectory { get; } = EnsureDirectory(
        Path.Combine(DataDirectory, "logs"));

    /// <summary>Archivo SQLite con la jerarquía, los recursos y los ajustes.</summary>
    public static string DatabaseFile { get; } = Path.Combine(DataDirectory, "vintree.db");

    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
