namespace Starsky.Desktop.Services;

public interface IFileEditService
{
    /// <summary>
    /// Downloads the file shown at <paramref name="currentUrl"/> (its <c>f</c> query value) and opens it
    /// in the default editor, registering the upload context so edits are synced back.
    /// </summary>
    Task<FileEditResult> OpenAsync(string currentUrl, string baseUrl, string? cookieHeader);
}

public sealed record FileEditResult(bool Success, string? Error = null)
{
    public static FileEditResult Ok { get; } = new(true);
    public static FileEditResult Fail(string error) => new(false, error);
}
