using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Interfaces;

// Entry point used by the API layer; hides how sources are called and combined.
public interface IAggregationService
{
    Task<AggregationResponse> AggregateAsync(AggregationQuery query, CancellationToken cancellationToken);
}
