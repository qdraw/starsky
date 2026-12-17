using System.Diagnostics.CodeAnalysis;
using System.Windows;
using Starsky.Desktop.Services;

namespace Starsky.Desktop.Presentation;

[ExcludeFromCodeCoverage]
public class WpfApplicationController : IApplicationController
{
    public void Shutdown() => Application.Current?.Shutdown();
}
