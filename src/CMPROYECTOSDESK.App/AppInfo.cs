namespace CMPROYECTOSDESK.App;

/// <summary>
/// Identidad visible del producto.
///
/// Está centralizada porque el nombre comercial y el nombre técnico son cosas distintas:
/// el usuario ve CMPROYECTOSDESK, mientras que los proyectos, los espacios de nombres y la
/// carpeta de datos siguen llamándose CMPROYECTOSDESK. Renombrar también lo técnico obligaría a
/// mover la carpeta de datos del usuario, con el riesgo de dejar atrás su jerarquía, así
/// que es un cambio aparte y deliberado.
/// </summary>
public static class AppInfo
{
    /// <summary>Nombre completo, el que se usa en títulos y avisos.</summary>
    public const string DisplayName = "CMPROYECTOSDESK";

    /// <summary>Primera parte del nombre, en el color de texto de la cabecera.</summary>
    public const string BrandPrimary = "CMPROYECTOS";

    /// <summary>Segunda parte, en el naranja de marca.</summary>
    public const string BrandAccent = "DESK";
}
