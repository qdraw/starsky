using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Starsky.Desktop.Composition;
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

        _services.GetRequiredService<ILogger<App>>().LogInformation("Starsky Desktop starting");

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

    protected override async void OnExit(ExitEventArgs e)
    {
        if (_services != null)
        {
            await _services.GetRequiredService<IApplicationLifecycle>().StopAsync();
            await _services.DisposeAsync();
        }

        base.OnExit(e);
    }

    [SuppressMessage("Style", "S2325:Remove unused parameter", Justification = "Required by WPF")]
    public void Connect(int connectionId, object target)
    {
        throw new NotImplementedException();
    }
}
