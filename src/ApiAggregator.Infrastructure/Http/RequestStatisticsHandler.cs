using System.Diagnostics;
using ApiAggregator.Core.Interfaces;

namespace ApiAggregator.Infrastructure.Http;

// Measures every outgoing HTTP attempt with a Stopwatch and records it per API.
// It sits inside the resilience pipeline, closest to the network: each retry is a separate
// real call to the API and is recorded as such, while cache hits and calls rejected by an
// open circuit never reach the network and are not counted.
internal sealed class RequestStatisticsHandler(IRequestStatisticsStore store, string apiName) : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var startedAt = Stopwatch.GetTimestamp();
        var succeeded = false;

        try
        {
            var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            succeeded = response.IsSuccessStatusCode;
            return response;
        }
        finally
        {
            // In finally, so timeouts and network errors are recorded too: they are real calls
            // that cost time, and leaving them out would make a failing API look fast.
            store.Record(apiName, Stopwatch.GetElapsedTime(startedAt), succeeded);
        }
    }
}
