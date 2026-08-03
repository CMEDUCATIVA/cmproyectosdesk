using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Convertir una ventana vinculada en un guardado.
///
/// Es lo que hace que un vínculo no se pueda perder. Mientras la fila es «una ventana»,
/// depende de que esa ventana exista y al cerrar el programa queda apuntando a nada. En
/// cuanto se sabe qué había dentro, la fila pasa a ser ese archivo o ese proyecto, igual que
/// si se hubiera añadido desde el disco, y ya sobrevive a todo.
/// </summary>
public class ResourcePromotionTests
{
    private static WorkspaceResource Ventana(string executable, string? commandLine) => new()
    {
        ResourceType = ResourceType.OpenWindow,
        Path = executable,
        ExecutablePath = executable,
        LastCommandLine = commandLine,
        LastKnownWindowHandle = 4242,
    };

    /// <summary>Un disco de mentira: lo que se diga que es archivo o carpeta, lo es.</summary>
    private static Func<string, PathKind> Disco(
        IEnumerable<string>? archivos = null, IEnumerable<string>? carpetas = null)
    {
        var files = new HashSet<string>(archivos ?? [], StringComparer.OrdinalIgnoreCase);
        var folders = new HashSet<string>(carpetas ?? [], StringComparer.OrdinalIgnoreCase);

        return path => files.Contains(path)
            ? PathKind.File
            : folders.Contains(path) ? PathKind.Directory : PathKind.None;
    }

    [Fact]
    public void UnDocumentoAbiertoConvierteLaFilaEnEseDocumento()
    {
        var recurso = Ventana(
            "C:\\Program Files\\draw.io\\draw.io.exe",
            "\"C:\\Program Files\\draw.io\\draw.io.exe\" \"D:\\planos\\Requisitos.drawio\"");

        var plan = ResourcePromotion.Plan(recurso, Disco(archivos: ["D:\\planos\\Requisitos.drawio"]));

        Assert.NotNull(plan);
        Assert.Equal("archivo", plan!.Description);

        ResourcePromotion.Apply(recurso, plan);

        // Ya no es una ventana: es el documento. Da igual que el programa se cierre.
        Assert.NotEqual(ResourceType.OpenWindow, recurso.ResourceType);
        Assert.Equal("D:\\planos\\Requisitos.drawio", recurso.Path);
    }

    [Fact]
    public void UnaCarpetaDeUnEditorConvierteLaFilaEnProyecto()
    {
        var recurso = Ventana(
            "C:\\VS Code\\Code.exe",
            "\"C:\\VS Code\\Code.exe\" \"D:\\trabajo\\ERP-DEEP\"");

        var plan = ResourcePromotion.Plan(recurso, Disco(carpetas: ["D:\\trabajo\\ERP-DEEP"]));

        Assert.NotNull(plan);
        Assert.Equal("proyecto", plan!.Description);

        ResourcePromotion.Apply(recurso, plan);

        Assert.Equal(ResourceType.VsCodeProject, recurso.ResourceType);
        Assert.Equal("D:\\trabajo\\ERP-DEEP", recurso.Path);
    }

    [Fact]
    public void ElGuardadoSeAbreConElProgramaQueLoTeniaAbierto()
    {
        // Lo que se vincula no es «esta carpeta», es «esta carpeta abierta en esto». Si al
        // convertirla se queda solo la ruta, la carpeta acaba abriéndose en el Explorador y
        // el documento en cualquier otro programa: se conserva el sitio y se pierde el
        // sentido.
        var recurso = Ventana(
            "C:\\VS Code\\Code.exe",
            "\"C:\\VS Code\\Code.exe\" \"D:\\trabajo\\ERP-DEEP\"");

        ResourcePromotion.Apply(
            recurso, ResourcePromotion.Plan(recurso, Disco(carpetas: ["D:\\trabajo\\ERP-DEEP"]))!);

        Assert.Equal("D:\\trabajo\\ERP-DEEP", recurso.Path);
        Assert.Equal("C:\\VS Code\\Code.exe", recurso.PreferredApplication);
    }

    [Fact]
    public void SiElUsuarioYaEligioProgramaNoSeLePisa()
    {
        var recurso = Ventana("C:\\VS Code\\Code.exe", "\"C:\\VS Code\\Code.exe\" \"D:\\notas.txt\"");
        recurso.PreferredApplication = "C:\\mi-editor.exe";

        ResourcePromotion.Apply(
            recurso, ResourcePromotion.Plan(recurso, Disco(archivos: ["D:\\notas.txt"]))!);

        Assert.Equal("C:\\mi-editor.exe", recurso.PreferredApplication);
    }

    [Fact]
    public void LaMismaCarpetaAbiertaConOtroProgramaEsUnaCarpetaNormal()
    {
        var recurso = Ventana("C:\\otro\\visor.exe", "\"C:\\otro\\visor.exe\" \"D:\\trabajo\\fotos\"");

        var plan = ResourcePromotion.Plan(recurso, Disco(carpetas: ["D:\\trabajo\\fotos"]));

        Assert.Equal("carpeta", plan!.Description);
        Assert.Equal(ResourceType.Folder, plan.Shape.ResourceType);
    }

    [Fact]
    public void UnProyectoRemotoSeGuardaComoLaOrdenCompleta()
    {
        // Por SSH o dentro de un contenedor no hay ruta local que valga, pero sí se puede
        // guardar qué hay que decirle al programa para volver a abrirlo. Sigue sin depender
        // de ninguna ventana, que es lo que importa.
        var recurso = Ventana(
            "C:\\VS Code\\Code.exe",
            "\"C:\\VS Code\\Code.exe\" --folder-uri \"vscode-remote://ssh-remote%2B192.168.1.62/opt/openproject\"");

        var plan = ResourcePromotion.Plan(recurso, Disco());

        Assert.NotNull(plan);
        Assert.Equal("programa", plan!.Description);

        ResourcePromotion.Apply(recurso, plan);

        Assert.Equal(ResourceType.Application, recurso.ResourceType);
        Assert.Contains("--folder-uri", recurso.Arguments!, StringComparison.Ordinal);
        Assert.NotEqual(ResourceType.OpenWindow, recurso.ResourceType);
    }

    [Fact]
    public void UnProgramaSinNadaDentroSeQuedaComoEsta()
    {
        // Un Bloc de notas en blanco no tiene nada guardado todavía. Convertirlo en «abre el
        // Bloc de notas» sería perder el título, que es lo único que ahora distingue esta
        // fila de cualquier otra del mismo programa.
        var recurso = Ventana("C:\\Windows\\notepad.exe", "\"C:\\Windows\\notepad.exe\"");

        Assert.Null(ResourcePromotion.Plan(recurso, Disco()));
    }

    [Fact]
    public void UnaRutaQueYaNoExisteNoConvierteNada()
    {
        var recurso = Ventana("C:\\word.exe", "\"C:\\word.exe\" \"D:\\borrado.docx\"");

        // El disco no tiene ese archivo: no hay guardado al que apuntar.
        Assert.Null(ResourcePromotion.Plan(recurso, Disco()));
    }

    [Fact]
    public void LasOpcionesNoSeConfundenConRutas()
    {
        var recurso = Ventana(
            "C:\\Office\\WINWORD.EXE",
            "\"C:\\Office\\WINWORD.EXE\" /n \"D:\\actas\\acta de reunión.docx\"");

        var plan = ResourcePromotion.Plan(recurso, Disco(archivos: ["D:\\actas\\acta de reunión.docx"]));

        Assert.Equal("archivo", plan!.Description);
        Assert.Equal("D:\\actas\\acta de reunión.docx", plan.Shape.Path);
    }

    [Fact]
    public void LoQueYaEsUnGuardadoNoSeVuelveAConvertir()
    {
        var recurso = new WorkspaceResource
        {
            ResourceType = ResourceType.WordDocument,
            Path = "D:\\acta.docx",
            LastCommandLine = "\"C:\\Office\\WINWORD.EXE\" \"D:\\otro.docx\"",
        };

        Assert.Null(ResourcePromotion.Plan(recurso, Disco(archivos: ["D:\\otro.docx"])));
    }

    [Fact]
    public void LosArgumentosDelUsuarioNoSePisan()
    {
        var recurso = Ventana(
            "C:\\VS Code\\Code.exe",
            "\"C:\\VS Code\\Code.exe\" --folder-uri \"vscode-remote://ssh-remote%2Bhost/opt/app\"");

        recurso.Arguments = "--mio";

        ResourcePromotion.Apply(recurso, ResourcePromotion.Plan(recurso, Disco())!);

        Assert.Equal("--mio", recurso.Arguments);
    }
}
