using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Presentation;
using Starsky.Desktop.Services;
using Starsky.Desktop.ViewModels;
using Starsky.Desktop.Windows;

namespace Starsky.Desktop.Composition;

/// <summary>The composition root: the only place that knows which implementation backs which interface.</summary>
public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddStarskyLogging(this IServiceCollection services) =>
        services.AddLogging(builder =>
        {
            builder.AddConsole();
            builder.AddProvider(new DailyFileLoggerProvider(ApplicationPaths.LogsDir));
            builder.SetMinimumLevel(LogLevel.Information);
        });

    public static IServiceCollection AddStarskyDesktop(this IServiceCollection services)
    {
        // Settings are read once when first requested, after App has ensured the directories exist.
        services.AddSingleton<ISettingsService>(sp =>
        {
            var settings = new SettingsService(sp.GetRequiredService<ILogger<SettingsService>>());
            settings.Load();
            return settings;
        });

        // Services (singletons: they hold process-wide state)
        services.AddSingleton<ILanguageService, LanguageService>();
        services.AddSingleton<IRoutePersistenceService, RoutePersistenceService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<IWebViewEnvironmentService, WebViewEnvironmentService>();
        services.AddSingleton<IFileDownloadService, FileDownloadService>();
        services.AddSingleton<IFileWatcherService, FileWatcherService>();
        services.AddSingleton<IBackendService, BackendService>();
        services.AddSingleton<IMountWatcherService, MountWatcherService>();
        services.AddSingleton<IMountWatcherLifecycle, MountWatcherLifecycle>();
        services.AddSingleton<IUpdateService, UpdateService>();
        services.AddSingleton<IRemoteUrlValidator, RemoteUrlValidator>();
        services.AddSingleton<IFileEditService, FileEditService>();
        services.AddSingleton<IExternalLauncher, ExternalLauncher>();
        services.AddSingleton<IWindowManager, WindowManager>();
        services.AddSingleton<IApplicationLifecycle, ApplicationLifecycle>();
        services.AddSingleton<UpdateCheckScheduler>();

        // WPF-specific implementations
        services.AddSingleton<IApplicationController, WpfApplicationController>();
        services.AddSingleton<IMainWindowFactory, MainWindowFactory>();
        services.AddSingleton<IDialogService, DialogService>();
        services.AddSingleton<ISplashService, SplashService>();

        // Windows and view models are created per use
        services.AddSingleton<MainWindowViewModelFactory>();
        services.AddTransient<MountWatcherMenuViewModel>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<UpdateViewModel>();
        services.AddTransient<SettingsWindow>();
        services.AddSingleton<Func<SettingsWindow>>(sp => sp.GetRequiredService<SettingsWindow>);
        services.AddTransient<UpdateWindow>();
        services.AddSingleton<Func<UpdateWindow>>(sp => sp.GetRequiredService<UpdateWindow>);

        return services;
    }
}
