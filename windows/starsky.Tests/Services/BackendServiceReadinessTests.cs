using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Starsky.Desktop.Services;

namespace starsky.Tests.Services;

/// <summary>
/// <see cref="BackendService.WaitUntilReadyAsync"/> against a real loopback listener that plays the
/// backend's health and version endpoints; no mocks.
/// </summary>
[TestClass]
[SupportedOSPlatform("windows")]
[OSCondition(OperatingSystems.Windows)]
public sealed class BackendServiceReadinessTests
{
    private sealed class SyncProgress : IProgress<string>
    {
        public List<string> Messages { get; } = [];
        public void Report(string value) => Messages.Add(value);
    }

    /// <summary>Serves requests until disposed; answers /api/health/version with <paramref name="versionStatus"/>.</summary>
    private sealed class FakeBackendServer : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly Task _loop;

        public int Port { get; } = FreePort();
        public List<string> Requests { get; } = [];

        public FakeBackendServer(HttpStatusCode versionStatus, int unhealthyResponses = 0)
        {
            _listener.Prefixes.Add($"http://localhost:{Port}/");
            _listener.Start();
            _loop = Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try
                    {
                        context = await _listener.GetContextAsync();
                    }
                    catch (Exception)
                    {
                        return;
                    }

                    lock (Requests)
                    {
                        Requests.Add($"{context.Request.HttpMethod} {context.Request.Url!.AbsolutePath}");
                    }

                    context.Response.StatusCode = context.Request.Url!.AbsolutePath.EndsWith("/version")
                        ? (int)versionStatus
                        : unhealthyResponses-- > 0 ? (int)HttpStatusCode.ServiceUnavailable : (int)HttpStatusCode.OK;
                    context.Response.Close();
                }
            });
        }

        private static int FreePort()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return port;
        }

        public void Dispose()
        {
            _listener.Close();
            _loop.Wait(TimeSpan.FromSeconds(2));
        }
    }

    [TestMethod]
    public async Task WaitUntilReady_HealthyBackend_ChecksHealthThenVersionAndReportsProgress()
    {
        using var server = new FakeBackendServer(HttpStatusCode.OK);
        var progress = new SyncProgress();

        await new BackendService(NullLogger<BackendService>.Instance).WaitUntilReadyAsync(server.Port, progress);

        Assert.AreSequenceEqual(
            ["GET /api/health", "POST /api/health/version"],
            server.Requests.ToArray());
        Assert.AreSequenceEqual(["Waiting for backend…", "Checking version…"], progress.Messages.ToArray());
    }

    [TestMethod]
    public async Task WaitUntilReady_BackendStartsSlowly_ReportsWaitingWhilePolling()
    {
        using var server = new FakeBackendServer(HttpStatusCode.OK, unhealthyResponses: 1);
        var progress = new SyncProgress();

        await new BackendService(NullLogger<BackendService>.Instance).WaitUntilReadyAsync(server.Port, progress);

        // initial message, one retry message after the 503, then the version check
        Assert.AreSequenceEqual(
            ["Waiting for backend…", "Waiting for backend…", "Checking version…"],
            progress.Messages.ToArray());
    }

    [TestMethod]
    public async Task WaitUntilReady_BackendStartsSlowly_WithoutProgressSink_StillWaits()
    {
        using var server = new FakeBackendServer(HttpStatusCode.OK, unhealthyResponses: 1);

        await new BackendService(NullLogger<BackendService>.Instance).WaitUntilReadyAsync(server.Port);

        Assert.HasCount(3, server.Requests);
    }

    [TestMethod]
    public async Task WaitUntilReady_WithoutProgressSink_StillWorks()
    {
        using var server = new FakeBackendServer(HttpStatusCode.OK);

        await new BackendService(NullLogger<BackendService>.Instance).WaitUntilReadyAsync(server.Port);

        Assert.HasCount(2, server.Requests);
    }

    [TestMethod]
    public async Task WaitUntilReady_IncompatibleVersion_Throws()
    {
        using var server = new FakeBackendServer(HttpStatusCode.BadRequest);

        var exception = await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
            new BackendService(NullLogger<BackendService>.Instance).WaitUntilReadyAsync(server.Port));

        Assert.Contains("incompatible", exception.Message);
    }
}
