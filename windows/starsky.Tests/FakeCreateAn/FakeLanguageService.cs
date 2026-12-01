using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeLanguageService : ILanguageService
{
    public IReadOnlyList<LanguageOption> Supported { get; } = [new("en", "English"), new("nl", "Nederlands")];
    public List<string?> Applied { get; } = [];
    public int ApplyFromSettingsCount;

    public void Apply(string? code) => Applied.Add(code);
    public void ApplyFromSettings() => ApplyFromSettingsCount++;
}
