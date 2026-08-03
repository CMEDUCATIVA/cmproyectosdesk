namespace CMPROYECTOSDESK.Application;

/// <summary>
/// Rutas locales de la aplicación. Todo lo que CMPROYECTOSDESK escribe vive bajo
/// <c>%LOCALAPPDATA%\CMPROYECTOSDESK</c>, nunca junto al ejecutable: así funciona igual
/// instalado en Archivos de programa que ejecutado en modo portable.
/// </summary>
public static class CMPROYECTOSDESKPaths
{
    /// <summary>Como se llamaba todo esto antes de que el producto tuviera su nombre.</summary>
    private const string NombreAnterior = "VinTree";

    private const string BaseAnterior = "vintree.db";

    private const string BaseActual = "cmproyectosdesk.db";

    /// <summary>Carpeta raíz de datos del usuario. Se crea si no existe.</summary>
    public static string DataDirectory { get; } = EnsureDirectory(Mudanza());

    /// <summary>Carpeta de registros con rotación diaria.</summary>
    public static string LogDirectory { get; } = EnsureDirectory(
        Path.Combine(DataDirectory, "logs"));

    /// <summary>Archivo SQLite con la jerarquía, los recursos y los ajustes.</summary>
    public static string DatabaseFile { get; } = Path.Combine(DataDirectory, BaseActual);

    /// <summary>
    /// Traslada los datos de la carpeta antigua a la nueva la primera vez que arranca la
    /// versión renombrada, y devuelve la carpeta buena.
    ///
    /// Sin esto, cambiarle el nombre al producto le vaciaría el panel al usuario: su árbol,
    /// sus ajustes y su sesión seguirían en la carpeta vieja y la aplicación empezaría de
    /// cero mirando una nueva. El nombre es cosa nuestra; los datos son suyos.
    ///
    /// Se mueve y no se copia, para que no queden dos verdades. Y si algo sale mal se sigue
    /// adelante con la carpeta nueva vacía: es preferible arrancar que no arrancar, y lo
    /// viejo se queda donde está, intacto y recuperable a mano.
    /// </summary>
    private static string Mudanza()
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var nueva = Path.Combine(local, "CMPROYECTOSDESK");
        var vieja = Path.Combine(local, NombreAnterior);

        try
        {
            if (!Directory.Exists(nueva) && Directory.Exists(vieja))
            {
                Directory.Move(vieja, nueva);
            }

            // La base de datos también cambia de nombre, y se lleva con ella sus dos archivos
            // de acompañamiento: sin el diario, SQLite daría por perdido lo último escrito.
            foreach (var sufijo in new[] { string.Empty, "-wal", "-shm" })
            {
                var antes = Path.Combine(nueva, BaseAnterior + sufijo);
                var despues = Path.Combine(nueva, BaseActual + sufijo);

                if (File.Exists(antes) && !File.Exists(despues))
                {
                    File.Move(antes, despues);
                }
            }
        }
        catch (Exception)
        {
            // Carpeta bloqueada por otro proceso, permisos, disco lleno. No hay a quién
            // avisar todavía —el registro aún no existe, vive dentro de esta misma carpeta—
            // y romper el arranque por esto sería peor que empezar en blanco.
        }

        return nueva;
    }

    private static string EnsureDirectory(string path)
    {
        Directory.CreateDirectory(path);
        return path;
    }
}
