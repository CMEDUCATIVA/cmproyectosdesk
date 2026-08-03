using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VinTree.App.Panel;
using VinTree.App.Services;
using VinTree.App.Theming;
using VinTree.App.Tray;
using VinTree.App.ViewModels;
using VinTree.App.Views;
using VinTree.Application;
using VinTree.Application.Abstractions;
using VinTree.Application.Services;
using VinTree.Persistence;
using VinTree.WindowsIntegration;

namespace VinTree.App.Composition;

/// <summary>
/// Registro de dependencias. Cada capa se engancha aquí y solo aquí: ni las vistas ni los
/// servicios se construyen unos a otros con <c>new</c>.
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddVinTree(this IServiceCollection services)
    {
        // Persistencia
        services.AddSingleton(provider => new VinTreeDatabase(
            VinTreePaths.DatabaseFile,
            provider.GetRequiredService<ILogger<VinTreeDatabase>>()));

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
