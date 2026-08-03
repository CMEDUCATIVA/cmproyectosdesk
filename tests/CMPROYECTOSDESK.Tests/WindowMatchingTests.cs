using Microsoft.Extensions.Logging.Abstractions;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Domain;
using CMPROYECTOSDESK.WindowsIntegration;
using Xunit;

namespace CMPROYECTOSDESK.Tests;

/// <summary>
/// Reconocer cuál de las ventanas abiertas es la que se vinculó.
///
/// Aquí estaba el fallo que hacía que el panel abriera «la que tienes delante» en vez de la
/// vinculada: en una ventana vinculada, la ruta guardada es el ejecutable, y se estaba
/// usando como si fuera el nombre del documento. «Code» aparece en el título de todas las
/// ventanas de VS Code, así que todas coincidían y ganaba la primera.
/// </summary>
public class WindowMatchingTests
{
    /// <summary>Escáner de mentira: devuelve las ventanas que le pongamos.</summary>
    private sealed class FakeScanner(params WindowReference[] windows) : IWindowScanner
    {
        public IReadOnlyList<WindowReference> GetWindows() => windows;

        public WindowReference? Describe(nint handle) =>
            windows.FirstOrDefault(w => w.Handle == handle);

        public bool IsPickable(nint handle) => Describe(handle) is not null;
    }

    private const string CodePath = @"C:\Users\yo\AppData\Local\Programs\Microsoft VS Code\Code.exe";

    private static WindowReference Window(nint handle, string title, int zOrder, string process = "Code") =>
        new()
        {
            Handle = handle,
            Title = title,
            ClassName = "Chrome_WidgetWin_1",
            ProcessId = (int)handle,
            ProcessName = process,
            ExecutablePath = CodePath,
            IsVisible = true,
            ZOrder = zOrder,
        };

    private static WorkspaceResource Linked(string title, long? handle) => new()
    {
        ResourceType = ResourceType.OpenWindow,
        Path = CodePath,
        ExecutablePath = CodePath,
        LastKnownProcessName = "Code",
        LastKnownWindowTitle = title,
        LastKnownWindowHandle = handle,
    };

    private static WindowMatchingService Matcher(params WindowReference[] windows) =>
        new(new FakeScanner(windows), new SinProyectos(), NullLogger<WindowMatchingService>.Instance);

    /// <summary>
    /// Aquí no se prueba el reconocimiento por proyecto, así que ninguna ventana declara
    /// tener uno y siguen valiendo los niveles de parecido de siempre.
    /// </summary>
    private sealed class SinProyectos : IWorkspaceHintReader
    {
        public string? LaunchArgumentFor(WindowReference window) => null;
    }

    /// <summary>Cada ventana declara el proyecto que muestra, por su identificador.</summary>
    private sealed class ConProyectos(Dictionary<nint, string> porVentana) : IWorkspaceHintReader
    {
        public string? LaunchArgumentFor(WindowReference window) =>
            porVentana.GetValueOrDefault(window.Handle);
    }

    private static WorkspaceResource Proyecto(string carpeta) => new()
    {
        ResourceType = ResourceType.VsCodeProject,
        Path = carpeta,
        ExecutablePath = CodePath,
        PreferredApplication = CodePath,

        // Aunque arrastre el identificador de una ventana anterior, que ahora es de otro
        // proyecto: es exactamente lo que pasaba en el equipo del usuario.
        LastKnownWindowHandle = 10,
        LastKnownProcessName = "Code",
    };

    [Fact]
    public void Un_proyecto_solo_reconoce_la_ventana_que_muestra_ese_proyecto()
    {
        // El caso real: cinco proyectos abiertos en el mismo editor. Sin esto, la fila se
        // conformaba con cualquier ventana del programa, decía «Abierto» señalando el
        // proyecto de otra fila, y el clic minimizaba aquella en vez de abrir la suya.
        var matcher = new WindowMatchingService(
            new FakeScanner(
                Window(10, "a.ts - OTRO - Visual Studio Code", 0),
                Window(20, "b.ts - ERP-DEEP - Visual Studio Code", 1)),
            new ConProyectos(new Dictionary<nint, string>
            {
                [10] = "\"D:\\trabajo\\OTRO\"",
                [20] = "\"D:\\trabajo\\ERP-DEEP\"",
            }),
            NullLogger<WindowMatchingService>.Instance);

        var match = matcher.Match(Proyecto("D:\\trabajo\\ERP-DEEP"));

        Assert.NotNull(match);
        Assert.Equal(20, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Exact, match.Confidence);
    }

    [Fact]
    public void Si_ninguna_ventana_muestra_ese_proyecto_esta_cerrado()
    {
        // Con el editor abierto en otros proyectos, este está cerrado. Decir «Abierto»
        // sería mentir, y el clic tiene que abrirlo en vez de tocar una ventana ajena.
        var matcher = new WindowMatchingService(
            new FakeScanner(Window(10, "a.ts - OTRO - Visual Studio Code", 0)),
            new ConProyectos(new Dictionary<nint, string> { [10] = "\"D:\\trabajo\\OTRO\"" }),
            NullLogger<WindowMatchingService>.Instance);

        Assert.Null(matcher.Match(Proyecto("D:\\trabajo\\ERP-DEEP")));
    }

    [Fact]
    public void Un_proyecto_remoto_se_reconoce_por_su_direccion()
    {
        const string remoto = "--folder-uri \"vscode-remote://ssh-remote%2Bhost/opt/app\"";

        var recurso = new WorkspaceResource
        {
            ResourceType = ResourceType.Application,
            Path = CodePath,
            ExecutablePath = CodePath,
            Arguments = remoto,
        };

        var matcher = new WindowMatchingService(
            new FakeScanner(
                Window(10, "a.rb - otro - Visual Studio Code", 0),
                Window(20, "b.rb - app [SSH: host] - Visual Studio Code", 1)),
            new ConProyectos(new Dictionary<nint, string>
            {
                [10] = "\"D:\\local\"",
                [20] = remoto,
            }),
            NullLogger<WindowMatchingService>.Instance);

        Assert.Equal(20, matcher.Match(recurso)!.WindowHandle);
    }

    [Fact]
    public void Con_el_identificador_vivo_se_usa_ese()
    {
        var matcher = Matcher(
            Window(10, "alfa - Visual Studio Code", 0),
            Window(20, "beta - Visual Studio Code", 1));

        var match = matcher.Match(Linked("beta - Visual Studio Code", 20));

        Assert.NotNull(match);
        Assert.Equal(20, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Exact, match.Confidence);
    }

    [Fact]
    public void Sin_identificador_se_reconoce_por_el_titulo_y_no_por_la_de_delante()
    {
        // El caso del fallo: la ventana se cerró y se volvió a abrir, así que el
        // identificador guardado ya no vale. La vinculada es «openproject», pero la que
        // está al frente es «otra cosa».
        var matcher = Matcher(
            Window(10, "otra cosa - Visual Studio Code", 0),
            Window(20, "openproject - Visual Studio Code", 1),
            Window(30, "tercer proyecto - Visual Studio Code", 2));

        var match = matcher.Match(Linked("openproject - Visual Studio Code", handle: null));

        Assert.NotNull(match);
        Assert.Equal(20, match!.WindowHandle);
    }

    [Fact]
    public void Un_identificador_de_otro_programa_se_descarta()
    {
        // Windows reutiliza los identificadores. Sin esta comprobación, el panel acabaría
        // minimizando la ventana de otra aplicación.
        var matcher = Matcher(
            Window(20, "Presupuesto - Word", 0, process: "WINWORD"),
            Window(30, "openproject - Visual Studio Code", 1));

        var match = matcher.Match(Linked("openproject - Visual Studio Code", 20));

        Assert.NotNull(match);
        Assert.Equal(30, match!.WindowHandle);
    }

    [Fact]
    public void Un_identificador_vivo_manda_aunque_el_titulo_haya_cambiado()
    {
        // Decisión deliberada: dentro de una sesión, el identificador es la señal más
        // fuerte que hay. Los títulos cambian todo el rato —basta con abrir otro archivo en
        // el editor—, así que desconfiar de un identificador vivo por eso rompería el
        // vínculo constantemente.
        var matcher = Matcher(
            Window(10, "openproject - Visual Studio Code", 0),
            Window(20, "ya estoy en otro archivo - Visual Studio Code", 1));

        var match = matcher.Match(Linked("openproject - Visual Studio Code", 20));

        Assert.NotNull(match);
        Assert.Equal(20, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Exact, match.Confidence);
    }

    [Fact]
    public void La_marca_del_programa_no_cuenta_para_decidir()
    {
        // «Visual Studio Code» está en las tres. Si contara, las tres empatarían y se
        // elegiría la de delante, que es exactamente el fallo que se corrige.
        var matcher = Matcher(
            Window(10, "Visual Studio Code", 0),
            Window(20, "informe anual - Visual Studio Code", 1));

        var match = matcher.Match(Linked("informe anual - Visual Studio Code", handle: null));

        Assert.NotNull(match);
        Assert.Equal(20, match!.WindowHandle);
    }

    [Fact]
    public void Con_varias_ventanas_y_ningun_parecido_no_se_inventa_una()
    {
        // Preferimos declarar el vínculo perdido a traer al frente una ventana ajena.
        var matcher = Matcher(
            Window(10, "alfa - Visual Studio Code", 0),
            Window(20, "beta - Visual Studio Code", 1));

        Assert.Null(matcher.Match(Linked("gamma - Visual Studio Code", handle: null)));
    }

    [Fact]
    public void Con_una_sola_ventana_del_programa_se_acepta()
    {
        var matcher = Matcher(Window(10, "informe - Visual Studio Code", 0));

        var match = matcher.Match(Linked("otro nombre - Visual Studio Code", handle: null));

        Assert.NotNull(match);
        Assert.Equal(10, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Heuristic, match.Confidence);
    }

    [Fact]
    public void Un_empate_baja_la_confianza()
    {
        // Dos ventanas igual de parecidas: se elige una, pero sin presumir de acierto. La
        // confianza rebajada es lo que impide que un cierre se lleve la mala.
        var matcher = Matcher(
            Window(10, "informe comercial - Visual Studio Code", 0),
            Window(20, "informe comercial - Visual Studio Code", 1));

        var match = matcher.Match(Linked("informe comercial - Visual Studio Code", handle: null));

        Assert.NotNull(match);
        Assert.Equal(10, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Heuristic, match.Confidence);
    }

    [Fact]
    public void Un_empate_da_siempre_la_misma_respuesta_aunque_cambie_el_orden_de_la_pantalla()
    {
        // Esta es la prueba del parpadeo. Antes el empate se resolvía por profundidad, así
        // que en cuanto una ventana pasaba al frente la respuesta cambiaba, y el icono de
        // la fila iba y venía entre «minimizar» y «restaurar» sin que nadie tocara nada.
        var recurso = Linked("informe comercial - Visual Studio Code", handle: null);

        var conUnOrden = Matcher(
            Window(10, "informe comercial - Visual Studio Code", 0),
            Window(20, "informe comercial - Visual Studio Code", 1));

        // La misma pantalla, con las dos ventanas intercambiadas de profundidad.
        var conElOtro = Matcher(
            Window(10, "informe comercial - Visual Studio Code", 1),
            Window(20, "informe comercial - Visual Studio Code", 0));

        Assert.Equal(
            conUnOrden.Match(recurso)!.WindowHandle,
            conElOtro.Match(recurso)!.WindowHandle);
    }

    [Fact]
    public void Una_pagina_se_reconoce_por_la_ventana_donde_se_vinculo()
    {
        // Sin esto la fila no tenía estado y el clic no hacía nada visible: ni traía la
        // página al frente ni minimizaba. Con su ventana viva, la fila dice «Abierto».
        var chrome = Window(50, "Documentos | CMPROYECTOS - Google Chrome", 0, process: "chrome");
        var matcher = Matcher(chrome);

        var pagina = new WorkspaceResource
        {
            ResourceType = ResourceType.WebPage,
            Url = "https://erp.cmeducativa.es/documents/83",
            LastKnownWindowHandle = 50,
            LastKnownProcessName = "chrome",
        };

        var match = matcher.Match(pagina);

        Assert.NotNull(match);
        Assert.Equal(50, match!.WindowHandle);
    }

    [Fact]
    public void Cerrada_su_ventana_una_pagina_no_se_agarra_a_otra_del_navegador()
    {
        // Todas las ventanas de un navegador se parecen entre sí, así que los niveles de
        // parecido encontrarían siempre una: la fila diría «Abierto» señalando una ventana
        // ajena y el clic la minimizaría.
        var otra = Window(60, "Otra cosa cualquiera - Google Chrome", 0, process: "chrome");
        var matcher = Matcher(otra);

        var pagina = new WorkspaceResource
        {
            ResourceType = ResourceType.WebPage,
            Url = "https://erp.cmeducativa.es/documents/83",
            LastKnownWindowHandle = 50,           // ya no existe
            LastKnownProcessName = "chrome",
            LastKnownWindowTitle = "Documentos | CMPROYECTOS - Google Chrome",
        };

        Assert.Null(matcher.Match(pagina));
    }

    [Fact]
    public void Un_grupo_de_pestañas_sigue_la_misma_regla()
    {
        var otra = Window(60, "Otra cosa - Google Chrome", 0, process: "chrome");
        var matcher = Matcher(otra);

        var grupo = new WorkspaceResource
        {
            ResourceType = ResourceType.TabGroup,
            Url = "https://uno.com",
            TabUrls = ["https://uno.com", "https://dos.com"],
            LastKnownWindowHandle = 50,
            LastKnownProcessName = "chrome",
        };

        Assert.Null(matcher.Match(grupo));

        grupo.LastKnownWindowHandle = 60;
        Assert.NotNull(matcher.Match(grupo));
    }

    [Fact]
    public void Un_documento_de_verdad_sigue_reconociendose_por_su_nombre()
    {
        // Los recursos de archivo no cambian de comportamiento: ahí la ruta sí es el
        // documento y el nivel que lo usa sigue en pie.
        var word = new WindowReference
        {
            Handle = 77,
            Title = "Presupuesto 2026 - Word",
            ClassName = "OpusApp",
            ProcessId = 77,
            ProcessName = "WINWORD",
            ExecutablePath = @"C:\Office\WINWORD.EXE",
            IsVisible = true,
        };

        var matcher = Matcher(word);

        var archivo = new WorkspaceResource
        {
            ResourceType = ResourceType.WordDocument,
            Path = @"D:\docs\Presupuesto 2026.docx",
            ExecutablePath = @"C:\Office\WINWORD.EXE",
        };

        var match = matcher.Match(archivo);

        Assert.NotNull(match);
        Assert.Equal(77, match!.WindowHandle);
        Assert.Equal(MatchConfidence.Strong, match.Confidence);
    }
}
