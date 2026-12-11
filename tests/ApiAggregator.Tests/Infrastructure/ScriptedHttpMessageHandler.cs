namespace ApiAggregator.Tests.Infrastructure;

// Primary handler whose behaviour depends on the attempt number, used to drive the real
// resilience pipeline through retries, timeouts and circuit breaking.
internal sealed class ScriptedHttpMessageHandler(Func<int, CancellationToken, Task<HttpResponseMessage>> respond)
    : HttpMessageHandler
{
    private int _callCount;

    public int CallCount => Volatile.Read(ref _callCount);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var attempt = Interlocked.Increment(ref _callCount);
        return respond(attempt, cancellationToken);
    }
}
