using System.IO;
using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Lo que se aprende de un programa mientras vive, para que sobreviva a su cierre.
///
/// La prueba de la lectura no usa ningún doble: le pregunta al **proceso de la propia
/// prueba**, del que se sabe con certeza con qué está arrancado. Es la única forma honesta
/// de comprobar que la lectura del bloque de entorno funciona de verdad; con un doble se
/// estaría comprobando el doble, no Windows.
/// </summary>
public class ProcessMemoryTests
{
    [Fact]
    public void LeeLaLineaDeOrdenesDeUnProcesoVivo()
    {
        var lector = new ProcessDetailsReader(NullLogger<ProcessDetailsReader>.Instance);

        var datos = lector.Read(Environment.ProcessId);

        Assert.NotNull(datos);
        Assert.False(string.IsNullOrWhiteSpace(datos!.CommandLine));

        // El programa que aparece en la línea leída tiene que ser el mismo que dice .NET.
        var programa = CommandLineText.ProgramOf(datos.CommandLine);
        Assert.False(string.IsNullOrWhiteSpace(programa));

        Assert.Equal(
            Path.GetFileName(Environment.ProcessPath),
            Path.GetFileName(programa),
            ignoreCase: true);
    }

    [Fact]
    public void LeeLaCarpetaDeTrabajoYElEjecutable()
    {
        var lector = new ProcessDetailsReader(NullLogger<ProcessDetailsReader>.Instance);

        var datos = lector.Read(Environment.ProcessId);

        Assert.NotNull(datos);
        Assert.Equal(Environment.ProcessPath, datos!.ExecutablePath, ignoreCase: true);
        Assert.False(string.IsNullOrWhiteSpace(datos.WorkingDirectory));
    }

    [Fact]
    public void UnProcesoQueNoExisteDevuelveNadaEnVezDeFallar()
    {
        var lector = new ProcessDetailsReader(NullLogger<ProcessDetailsReader>.Instance);

        // Identificador imposible: lo que se comprueba es que no lanza.
        Assert.Null(lector.Read(int.MaxValue - 1));
        Assert.Null(lector.Read(0));
        Assert.Null(lector.Read(-5));
    }

    // ------------------------------------------------------------ Partir la línea

    [Theory]
    [InlineData("\"C:\\Archivos\\WINWORD.EXE\" /n \"D:\\acta.docx\"", "/n \"D:\\acta.docx\"")]
    [InlineData("\"C:\\Archivos\\WINWORD.EXE\"", "")]
    [InlineData("notepad.exe D:\\notas.txt", "D:\\notas.txt")]
    [InlineData("notepad.exe", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void SeparaLosArgumentosDelPrograma(string? linea, string esperado) =>
        Assert.Equal(esperado, CommandLineText.ArgumentsOf(linea));

    [Fact]
    public void UnaComillaSinCerrarNoInventaUnCorte()
    {
        // Línea mal formada: más vale quedarse sin argumentos que pasarle basura al programa.
        Assert.Equal(string.Empty, CommandLineText.ArgumentsOf("\"C:\\sin cerrar.exe /n"));
        Assert.Null(CommandLineText.ProgramOf("\"C:\\sin cerrar.exe /n"));
    }

    [Theory]
    [InlineData("\"C:\\Archivos\\WINWORD.EXE\" /n", "C:\\Archivos\\WINWORD.EXE")]
    [InlineData("notepad.exe D:\\notas.txt", "notepad.exe")]
    [InlineData("notepad.exe", "notepad.exe")]
    public void SacaElProgramaDeLaLinea(string linea, string esperado) =>
        Assert.Equal(esperado, CommandLineText.ProgramOf(linea));
}
