using Microsoft.Extensions.Logging.Abstractions;
using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.Helpers;

internal static class TestSettings
{
    /// <summary>A real <see cref="SettingsService"/> backed by a unique temp file, never the user's settings.</summary>
    public static SettingsService Create(Action<DesktopSettings>? configure = null)
    {
        var file = Path.Combine(Path.GetTempPath(), $"starsky-test-settings-{Guid.NewGuid()}.json");
        var service = new SettingsService(NullLogger<SettingsService>.Instance, file);
        configure?.Invoke(service.Current);
        return service;
    }
}
