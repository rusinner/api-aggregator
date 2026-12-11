using Polly.Timeout;

namespace ApiAggregator.Infrastructure.Http;

// Sits outside the resilience pipeline and turns Polly's timeout exception into the BCL
// TimeoutException, so Core can report timeouts without taking a dependency on Polly.
internal sealed class ResilienceExceptionTranslationHandler : DelegatingHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (TimeoutRejectedException exception)
        {
            throw new TimeoutException("The external API did not respond within the configured timeout.", exception);
        }
    }
}
