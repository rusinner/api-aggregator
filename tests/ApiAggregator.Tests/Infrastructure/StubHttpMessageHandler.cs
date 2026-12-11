using System.Net;
using System.Text;

namespace ApiAggregator.Tests.Infrastructure;

// Replaces the network: returns a canned response (or throws) and records the request,
// so clients are tested for what they send and how they map what they receive.
internal sealed class StubHttpMessageHandler : HttpMessageHandler
{
    private readonly Func<HttpResponseMessage> _respond;

    private StubHttpMessageHandler(Func<HttpResponseMessage> respond) => _respond = respond;

    public HttpRequestMessage? LastRequest { get; private set; }

    public static StubHttpMessageHandler Returning(HttpStatusCode statusCode, string jsonBody) =>
        new(() => new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(jsonBody, Encoding.UTF8, "application/json"),
        });

    public static StubHttpMessageHandler Throwing(Exception exception) => new(() => throw exception);

    public HttpClient CreateClient(string baseUrl) => new(this) { BaseAddress = new Uri(baseUrl) };

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        LastRequest = request;
        return Task.FromResult(_respond());
    }
}
