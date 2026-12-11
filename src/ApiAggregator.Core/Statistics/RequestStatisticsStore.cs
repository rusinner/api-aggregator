using System.Collections.Concurrent;
using ApiAggregator.Core.Interfaces;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Core.Statistics;

// Thread-safe in-memory statistics store, shared by all requests (registered as a singleton).
//
// Design: one ApiState per API in a ConcurrentDictionary. Each ApiState keeps all of its
// counters in a single immutable object that is replaced atomically with
// Interlocked.CompareExchange. Separate Interlocked.Increment calls per field would also give
// exact totals, but a reader could then see a request counted in TotalRequests and not yet in
// the duration sum (a skewed average) or in a bucket. Swapping one immutable object means every
// snapshot is internally consistent, without taking a lock on the request path.
public sealed class RequestStatisticsStore(IOptions<StatisticsOptions> options, TimeProvider timeProvider)
    : IRequestStatisticsStore
{
    private readonly StatisticsOptions _options = options.Value;
    private readonly ConcurrentDictionary<string, ApiState> _apis = new(StringComparer.Ordinal);

    public void Record(string api, TimeSpan duration, bool succeeded)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(api);

        // GetOrAdd may run the factory twice under a race, but only one instance is ever stored.
        var state = _apis.GetOrAdd(api, static _ => new ApiState());

        state.Add(duration.Ticks, succeeded, Classify(duration));
        state.AddSample(new RequestSample(timeProvider.GetUtcNow(), duration, succeeded), _options.MaxSamplesPerApi);
    }

    public StatisticsSnapshot GetSnapshot() => new()
    {
        GeneratedAt = timeProvider.GetUtcNow(),
        FastThresholdMs = _options.FastThresholdMs,
        SlowThresholdMs = _options.SlowThresholdMs,
        // An API is added to the dictionary just before its first call is counted; skipping
        // zero-request entries means a reader never sees an API that has not been called yet.
        Apis = [.. _apis
            .Select(pair => ToApiStatistics(pair.Key, pair.Value.Counters))
            .Where(statistics => statistics.TotalRequests > 0)
            .OrderBy(statistics => statistics.Api, StringComparer.Ordinal)],
    };

    public IReadOnlyList<RequestSample> GetRecentSamples(string api) =>
        _apis.TryGetValue(api, out var state) ? state.Samples : [];

    private Bucket Classify(TimeSpan duration)
    {
        var milliseconds = duration.TotalMilliseconds;

        if (milliseconds < _options.FastThresholdMs)
        {
            return Bucket.Fast;
        }

        return milliseconds > _options.SlowThresholdMs ? Bucket.Slow : Bucket.Average;
    }

    private static ApiStatistics ToApiStatistics(string api, ApiCounters counters) => new()
    {
        Api = api,
        TotalRequests = counters.Requests,
        FailedRequests = counters.Failed,
        AverageResponseTimeMs = AverageMs(counters.TotalTicks, counters.Requests),
        Fast = ToBucketStatistics(counters.Fast),
        Average = ToBucketStatistics(counters.Average),
        Slow = ToBucketStatistics(counters.Slow),
    };

    private static BucketStatistics ToBucketStatistics(BucketCounter bucket) =>
        new(bucket.Requests, AverageMs(bucket.TotalTicks, bucket.Requests));

    private static double AverageMs(long totalTicks, long requests) =>
        requests == 0 ? 0 : Math.Round((double)totalTicks / requests / TimeSpan.TicksPerMillisecond, 2);

    private enum Bucket
    {
        Fast,
        Average,
        Slow,
    }

    // Mutable holder for one API: the counters reference is swapped atomically; samples are a
    // lock-free queue trimmed to a maximum size.
    private sealed class ApiState
    {
        private readonly ConcurrentQueue<RequestSample> _samples = new();
        private ApiCounters _counters = ApiCounters.Empty;

        public ApiCounters Counters => Volatile.Read(ref _counters);

        public RequestSample[] Samples => _samples.ToArray();

        public void Add(long ticks, bool succeeded, Bucket bucket)
        {
            // Optimistic update: build the next counters from the current ones and publish them
            // only if no other thread published in between; otherwise retry from the newer value.
            ApiCounters current;
            ApiCounters updated;
            do
            {
                current = Volatile.Read(ref _counters);
                updated = current.Add(ticks, succeeded, bucket);
            }
            while (!ReferenceEquals(Interlocked.CompareExchange(ref _counters, updated, current), current));
        }

        public void AddSample(RequestSample sample, int maxSamples)
        {
            _samples.Enqueue(sample);

            // Concurrent writers can overshoot the limit for a moment; each one trims the oldest
            // samples until the queue is back within bounds.
            while (_samples.Count > maxSamples && _samples.TryDequeue(out _))
            {
            }
        }
    }

    // Immutable: a new instance per recorded call, so a reader always sees one consistent state.
    private sealed record ApiCounters(
        long Requests,
        long Failed,
        long TotalTicks,
        BucketCounter Fast,
        BucketCounter Average,
        BucketCounter Slow)
    {
        public static readonly ApiCounters Empty = new(0, 0, 0, default, default, default);

        public ApiCounters Add(long ticks, bool succeeded, Bucket bucket) => new(
            Requests + 1,
            succeeded ? Failed : Failed + 1,
            TotalTicks + ticks,
            bucket == Bucket.Fast ? Fast.Add(ticks) : Fast,
            bucket == Bucket.Average ? Average.Add(ticks) : Average,
            bucket == Bucket.Slow ? Slow.Add(ticks) : Slow);
    }

    private readonly record struct BucketCounter(long Requests, long TotalTicks)
    {
        public BucketCounter Add(long ticks) => new(Requests + 1, TotalTicks + ticks);
    }
}
