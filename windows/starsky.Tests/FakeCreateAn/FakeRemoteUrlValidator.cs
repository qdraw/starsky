using Starsky.Desktop.Models;
using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeRemoteUrlValidator : IRemoteUrlValidator
{
    public UrlValidationResult Result { get; set; } = new(true, null);
    public List<string> Validated { get; } = [];

    public Task<UrlValidationResult> ValidateAsync(string url)
    {
        Validated.Add(url);
        return Task.FromResult(Result);
    }
}
