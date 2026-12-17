using Starsky.Desktop.Models;

namespace Starsky.Desktop.Services;

public interface IRemoteUrlValidator
{
    Task<UrlValidationResult> ValidateAsync(string url);
}
