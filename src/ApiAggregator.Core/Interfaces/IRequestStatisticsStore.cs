using ApiAggregator.Core.Statistics;

namespace ApiAggregator.Core.Interfaces;

// Thread-safe, in-memory record of every outgoing call to an external API.
public interface IRequestStatisticsStore
{
    void Record(string api, TimeSpan duration, bool succeeded);

    StatisticsSnapshot GetSnapshot();

    // Bounded, oldest first; used to compare recent performance with the overall average.
    IReadOnlyList<RequestSample> GetRecentSamples(string api);
}
