using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using CMPROYECTOSDESK.App.Panel;
using CMPROYECTOSDESK.App.Services;
using CMPROYECTOSDESK.App.Theming;
using CMPROYECTOSDESK.App.Tray;
using CMPROYECTOSDESK.App.ViewModels;
using CMPROYECTOSDESK.App.Views;
using CMPROYECTOSDESK.Application;
using CMPROYECTOSDESK.Application.Abstractions;
using CMPROYECTOSDESK.Application.Services;
using CMPROYECTOSDESK.Persistence;
using CMPROYECTOSDESK.WindowsIntegration;

namespace CMPROYECTOSDESK.App.Composition;

/// <summary>
/// Registro de dependencias. Cada capa se engancha aquí y solo aquí: ni las vistas ni los
/// servicios se construyen unos a otros con <c>new</c>.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddCMPROYECTOSDESK(this IServiceCollection services)
    {
        // Persistencia
        services.AddSingleton(provider => new CMPROYECTOSDESKDatabase(
            CMPROYECTOSDESKPaths.DatabaseFile,
            provider.GetRequiredService<ILogger<CMPROYECTOSDESKDatabase>>()));

        services.AddSingleton<ITreeRepository, SqliteTreeRepository>();
        services.AddSingleton<ISettingsService, SqliteSettingsService>();

        // Lógica de aplicación
        services.AddSingleton<TreeManagementService>();
        services.AddSingleton<SampleTreeSeeder>();
        services.AddSingleton<ResourceStateService>();
        services.AddSingleton<ResourceActionService>();
        services.AddSingleton<ResourceMemoryService>();
        services.AddSingleton<BranchActivationService>();

        // Integración con Windows
        services.AddSingleton<IMonitorService, MonitorService>();
        services.AddSingleton<IThemeWatcher, SystemThemeWatcher>();
        services.AddSingleton<IEdgeActivationService, EdgeActivationService>();
        services.AddSingleton<IGlobalHotkeyService, GlobalHotkeyService>();
        services.AddSingleton<IPanelWindowEffects, PanelWindowEffects>();
        services.AddSingleton<IWindowController, WindowControlService>();
        services.AddSingleton<IBrowserCatalog, BrowserCatalog>();
        services.AddSingleton<IStartupRegistration, StartupRegistrationService>();
        services.AddSingleton<IWindowScanner, WindowScannerService>();
        services.AddSingleton<IWindowPicker, WindowPickerService>();
        // El resolutor decide qué es la ventana señalada; los dos lectores hacen el trabajo
        // de averiguarlo, cada uno con su tecnología: COM para el Explorador y automatización
        // de interfaz para el navegador.
        services.AddSingleton<ExplorerFolderReader>();
        services.AddSingleton<BrowserTabReader>();
        services.AddSingleton<IWindowContentResolver, WindowContentResolver>();
        services.AddSingleton<IWindowMatcher, WindowMatchingService>();
        services.AddSingleton<IOpenResourceLocator, OpenResourceLocator>();
        services.AddSingleton<IResourceLauncher, ShellResourceLauncher>();
        services.AddSingleton<IWindowThumbnails, DwmThumbnailService>();
        services.AddSingleton<IProcessDetailsReader, ProcessDetailsReader>();
        services.AddSingleton<IWorkspaceHintReader, VsCodeWorkspaceReader>();
        services.AddSingleton<ShellIconProvider>();

        // Presentación
        services.AddSingleton<DialogService>();
        services.AddSingleton<EnvironmentSessionService>();
        services.AddSingleton<ServerCredentialStore>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<AutoSaveScheduler>();
        services.AddSingleton<PanelViewModel>();
        services.AddSingleton<PanelWindow>();
        services.AddSingleton<ThumbnailBubbles>();
        services.AddSingleton<PanelController>();
        services.AddSingleton<TrayIconService>();

        return services;
    }
}
