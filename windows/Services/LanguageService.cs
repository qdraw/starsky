using System.Globalization;

namespace Starsky.Desktop.Services;

public class LanguageService(ISettingsService settings) : ILanguageService
{
    // Captured before Apply overrides the culture: the user's Windows display language.
    // InstalledUICulture is the language Windows was installed with, which can differ.
    private static readonly CultureInfo SystemUiCulture = CultureInfo.CurrentUICulture;

    internal static string SystemUiCultureName => SystemUiCulture.Name;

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
            : SystemUiCulture;
}
