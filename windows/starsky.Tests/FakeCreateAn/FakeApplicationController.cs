using Starsky.Desktop.Services;

namespace starsky.Tests.FakeCreateAn;

internal sealed class FakeApplicationController : IApplicationController
{
    public int ShutdownCount;

    public void Shutdown() => ShutdownCount++;
}
