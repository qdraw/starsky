using System.Net.Http;

namespace starsky.Tests.Helpers;

internal sealed class FakeHttpMessageHandler(params HttpResponseMessage[] responses)
	: HttpMessageHandler
{
    private readonly Queue<HttpResponseMessage> _responses = new(responses);
    private HttpResponseMessage? _last;

    /// <summary>
    ///     Headers of every request that was sent (the request itself is disposed by the caller)
    /// </summary>
    public List<Dictionary<string, string>> RequestHeaders { get; } = [];

    public FakeHttpMessageHandler(HttpStatusCode status, string content = "")
        : this(new HttpResponseMessage(status) { Content = new StringContent(content) }) { }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        RequestHeaders.Add(request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value),
            StringComparer.OrdinalIgnoreCase));

        if (_responses.Count > 0)
        {
	        _last = _responses.Dequeue();
        }

        return Task.FromResult(_last ?? new HttpResponseMessage(HttpStatusCode.OK));
    }
}
