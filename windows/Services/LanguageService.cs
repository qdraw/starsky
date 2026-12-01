using System.Globalization;

namespace Starsky.Desktop.Services;

public class LanguageService(ISettingsService settings) : ILanguageService
{
    public static readonly IReadOnlyList<LanguageOption> SupportedLanguages =
    [
        new("en", "English"),
        new("nl", "Nederlands")
    ];

    public IReadOnlyList<LanguageOption> Supported => SupportedLanguages;

    public void ApplyFromSettings() => Apply(settings.Current.Language);

    public void Apply(string? code)
    {
        var culture = Resolve(code);

        // Default* covers threads created later (background work); Current covers the calling thread.
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture = culture;
    }

    /// <summary>An empty or unsupported code follows the Windows display language.</summary>
    internal static CultureInfo Resolve(string? code) =>
        SupportedLanguages.Any(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase))
            ? new CultureInfo(code!)
            : CultureInfo.InstalledUICulture;
}
