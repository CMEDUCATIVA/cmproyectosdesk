using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Serilog;
using CMPROYECTOSDESK.App.Composition;
using CMPROYECTOSDESK.App.Panel;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.App.Tray;
using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.Application;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;

namespace CMPROYECTOSDESK.App;

/// <summary>
/// Punto de entrada y raíz de composición. La aplicación no tiene ventana principal en el
/// sentido clásico: vive en la bandeja y muestra el panel lateral bajo demanda, por eso
/// el modo de apagado es explícito.
/// </summary>
public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Global\CMPROYECTOSDESK.SingleInstance";

    private IHost? _host;
    private Mutex? _singleInstanceMutex;

    /// <summary>Contenedor de servicios, accesible para las vistas creadas por XAML.</summary>
    public static IServiceProvider Services =>
        ((App)Current)._host?.Services
        ?? throw new InvalidOperationException("El contenedor todavía no está construido.");

    // async void es correcto aquí: es el manejador de un evento del ciclo de vida de WPF y
    // el cuerpo entero está protegido. Bloquear el hilo de interfaz esperando a la base de
    // datos sí sería un error, porque la carga del árbol necesita ese mismo hilo.
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Una sola instancia: dos paneles compitiendo por el borde de la pantalla y por el
        // mismo archivo SQLite no tiene sentido.
        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var isNew);
        if (!isNew)
        {
            MessageBox.Show(
                $"{AppInfo.DisplayName} ya se está ejecutando. Búscalo en el área de notificación.",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        ConfigureLogging();

        _host = Host.CreateDefaultBuilder()
            // La raíz de contenido debe ser la carpeta del ejecutable, no el directorio
            // desde el que se lanzó: al iniciarse con Windows ese directorio es imprevisible.
            .UseContentRoot(AppContext.BaseDirectory)
            .UseSerilog()
            .ConfigureServices((_, services) =>
            {
                services.AddSingleton<IHostLifetime, DesktopHostLifetime>();
                services.AddCMPROYECTOSDESK();
            })
            .Build();

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        _host.Start();

        var logger = _host.Services.GetRequiredService<ILogger<App>>();
        logger.LogInformation(
            "{App} iniciado. Datos en {DataDirectory}", AppInfo.DisplayName, CMPROYECTOSDESKPaths.DataDirectory);

        try
        {
            // Los ajustes primero: el panel necesita saber en qué borde y en qué monitor
            // vive antes de crear su ventana.
            await _host.Services.GetRequiredService<ISettingsService>().LoadAsync();

            // El panel se crea oculto: aparece cuando el usuario toca el borde, pulsa el
            // atajo o usa el icono de bandeja (§2).
            _host.Services.GetRequiredService<PanelController>().Initialize();

            // Solo hace algo en la primera ejecución, con la base recién creada (§31).
            await _host.Services.GetRequiredService<SampleTreeSeeder>().SeedIfEmptyAsync();

            await _host.Services.GetRequiredService<PanelViewModel>().InitializeAsync();

            // El reloj del guardado automático arranca después del árbol: guarda lo que se
            // haya aprendido de los programas vinculados, y antes de cargarlo no hay nada.
            _host.Services.GetRequiredService<AutoSaveScheduler>().Apply();

            var tray = _host.Services.GetRequiredService<TrayIconService>();
            tray.Initialize();
            tray.ShowStartupHint();
        }
        catch (Exception ex)
        {
            logger.LogCritical(ex, "{App} no ha podido arrancar.", AppInfo.DisplayName);

            MessageBox.Show(
                $"{AppInfo.DisplayName} no ha podido arrancar:\n\n{ex.Message}\n\n" +
                $"Hay más detalle en {CMPROYECTOSDESKPaths.LogDirectory}",
                AppInfo.DisplayName,
                MessageBoxButton.OK,
                MessageBoxImage.Error);

            Shutdown();
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_host is not null)
        {
            // Última oportunidad de no perder lo aprendido en el último rato: se guarda
            // antes de soltar nada. Es una escritura de unas pocas filas y se espera a que
            // termine, porque después de esto ya no hay proceso donde reintentarlo.
            var autoSave = _host.Services.GetRequiredService<AutoSaveScheduler>();
            autoSave.SaveNowAsync().GetAwaiter().GetResult();
            autoSave.Dispose();

            // Los servicios con recursos nativos —hook de ratón, atajo global e icono de
            // bandeja— se liberan explícitamente antes de tirar el contenedor.
            _host.Services.GetRequiredService<TrayIconService>().Dispose();
            _host.Services.GetRequiredService<PanelController>().Dispose();
            _host.Services.GetRequiredService<IEdgeActivationService>().Dispose();
            _host.Services.GetRequiredService<IGlobalHotkeyService>().Dispose();

            _host.StopAsync(TimeSpan.FromSeconds(3)).GetAwaiter().GetResult();
            _host.Dispose();
        }

        Log.CloseAndFlush();

        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    private static void ConfigureLogging()
    {
        // Rotación diaria con retención acotada: §30 exige registrar errores sin que el
        // archivo crezca indefinidamente.
        // Con CMPROYECTOSDESK_LOG=debug se registra el detalle fino (aparición del panel, hook del
        // borde, coincidencia de ventanas). Sin la variable, solo lo relevante.
        var verbose = string.Equals(
            Environment.GetEnvironmentVariable("CMPROYECTOSDESK_LOG"), "debug", StringComparison.OrdinalIgnoreCase);

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Is(verbose ? Serilog.Events.LogEventLevel.Debug : Serilog.Events.LogEventLevel.Information)
            .WriteTo.File(
                Path.Combine(CMPROYECTOSDESKPaths.LogDirectory, "cmproyectosdesk-.log"),
                rollingInterval: Serilog.RollingInterval.Day,
                retainedFileCountLimit: 7,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: true)
            .WriteTo.Debug()
            .CreateLogger();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log.Error(e.Exception, "Excepción no controlada en el hilo de interfaz");

        // Un fallo en una acción concreta no debe tumbar el panel entero.
        e.Handled = true;
        MessageBox.Show(
            $"Se ha producido un error inesperado:\n\n{e.Exception.Message}",
            AppInfo.DisplayName,
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
    }

    private static void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        Log.Fatal(e.ExceptionObject as Exception, "Excepción no controlada fuera del hilo de interfaz");
        Log.CloseAndFlush();
    }
}
