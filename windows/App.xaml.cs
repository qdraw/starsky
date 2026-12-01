using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Composition;
using Starsky.Desktop.Mvvm;
using Starsky.Desktop.Services;

namespace Starsky.Desktop;

/// <summary>Entry point: builds the container and drives startup/shutdown through the lifecycle service.</summary>
[ExcludeFromCodeCoverage]
public partial class App : Application
{
    private ServiceProvider? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ApplicationPaths.EnsureDirectories();

        _services = new ServiceCollection()
            .AddStarskyLogging()
            .AddStarskyDesktop()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        // Before any window or message is created, so all of them use the chosen language.
        _services.GetRequiredService<ILanguageService>().ApplyFromSettings();

        var logger = _services.GetRequiredService<ILogger<App>>();
        logger.LogInformation("Starsky Desktop starting");

        AsyncRelayCommand.UnhandledError = ex =>
        {
            logger.LogError(ex, "Command failed");
            _services.GetRequiredService<IDialogService>().ShowError(ex.Message);
        };

        var splash = _services.GetRequiredService<ISplashService>();
        var progress = splash.Show();

        var result = await _services.GetRequiredService<IApplicationLifecycle>().StartAsync(progress);
        splash.Close();

        if (!result.Success)
        {
            _services.GetRequiredService<IDialogService>().ShowError(result.Error!);
            Shutdown();
            return;
        }

        _services.GetRequiredService<UpdateCheckScheduler>().ScheduleStartupCheck(TimeSpan.FromSeconds(5));
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_services != null)
        {
            // Block until the backend is stopped: the process ends when OnExit returns, and an
            // unawaited stop would leave the backend running.
            _services.GetRequiredService<IApplicationLifecycle>().StopAsync().GetAwaiter().GetResult();
            _services.Dispose();
        }

        base.OnExit(e);
    }

    [SuppressMessage("Style", "S2325:Remove unused parameter", Justification = "Required by WPF")]
    public void Connect(int connectionId, object target)
    {
        throw new NotImplementedException();
    }
}
