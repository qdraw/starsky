using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace Starsky.Desktop.Services;

[ExcludeFromCodeCoverage]
public class ExternalLauncher : IExternalLauncher
{
    public void Open(string url) => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
}
