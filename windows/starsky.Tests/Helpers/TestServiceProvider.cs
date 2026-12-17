using Microsoft.Extensions.DependencyInjection;
using Starsky.Desktop.Composition;
using Starsky.Desktop.Services;

namespace starsky.Tests.Helpers;

internal static class TestServiceProvider
{
    /// <summary>The real composition root, with settings pointed at a temp file instead of the user's.</summary>
    public static ServiceProvider Build()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddStarskyDesktop();
        services.AddSingleton<ISettingsService>(TestSettings.Create());
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
    }
}
