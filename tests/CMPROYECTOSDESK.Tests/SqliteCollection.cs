using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Las pruebas que abren una base de datos de verdad van en fila, no a la vez.
///
/// No es manía: cada una crea su archivo en la carpeta temporal y, al terminar, vacía el
/// almacén de conexiones de SQLite para poder borrarlo. Ese vaciado es **global al proceso**,
/// así que una clase cerrando sus conexiones mientras otra estaba a mitad de una consulta
/// tumbaba a la segunda. Se veía como lo que era: un fallo suelto, distinto cada vez, en una
/// de cada cinco ejecuciones.
///
/// Poner todas en la misma colección de xUnit las serializa y el fallo desaparece, sin
/// renunciar a que el resto de la batería siga corriendo en paralelo.
/// </summary>
[CollectionDefinition(Name)]
public sealed class SqliteCollection
{
    public const string Name = "base de datos";
}
