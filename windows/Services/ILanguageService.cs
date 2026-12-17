namespace Starsky.Desktop.Services;

/// <param name="Code">Culture code stored in settings; empty means "follow Windows".</param>
/// <param name="DisplayName">Shown in the picker. Languages are named in themselves so they stay findable.</param>
public sealed record LanguageOption(string Code, string DisplayName);

public interface ILanguageService
{
    /// <summary>The languages the app ships translations for.</summary>
    IReadOnlyList<LanguageOption> Supported { get; }

    /// <summary>Sets the UI language for windows and messages created from now on.</summary>
    void Apply(string? code);

    /// <summary>Applies the language saved in settings; call once at startup.</summary>
    void ApplyFromSettings();
}
