using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.Caching;

// In-memory implementation of the per-source result cache. Each key holds one entry that
// lives for the stale TTL; freshness is decided from its age, so a single entry serves both
// as the cached answer and as the fallback.
public sealed class MemorySourceResultCache : ISourceResultCache, IDisposable
{
    // A dedicated MemoryCache, so the size limit applies only to our entries and does not
    // force every other IMemoryCache user in the app to declare entry sizes.
    private readonly MemoryCache _cache;
    private readonly CacheOptions _options;
    private readonly TimeProvider _timeProvider;

    public MemorySourceResultCache(IOptions<CacheOptions> options, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
        _timeProvider = timeProvider;
        _cache = new MemoryCache(new MemoryCacheOptions { SizeLimit = _options.MaxEntries });
    }

    public CachedSourceResult? GetFresh(string source, AggregationQuery query) =>
        GetYoungerThan(source, query, _options.FreshTtl);

    public CachedSourceResult? GetLastKnownGood(string source, AggregationQuery query) =>
        GetYoungerThan(source, query, _options.StaleTtl);

    public void Store(string source, AggregationQuery query, IReadOnlyList<AggregatedItem> items)
    {
        var entry = new CachedSourceResult(items, _timeProvider.GetUtcNow());

        _cache.Set(SourceCacheKey.For(source, query), entry, new MemoryCacheEntryOptions
        {
            // Expiry here only frees memory; the age checks above decide what is served.
            AbsoluteExpirationRelativeToNow = _options.StaleTtl,
            Size = 1,
        });
    }

    public void Dispose() => _cache.Dispose();

    // Age is checked against TimeProvider rather than relying on MemoryCache expiry, which
    // keeps fresh/stale decisions exact and testable with a fake clock.
    private CachedSourceResult? GetYoungerThan(string source, AggregationQuery query, TimeSpan maxAge) =>
        _cache.TryGetValue(SourceCacheKey.For(source, query), out CachedSourceResult? entry) &&
        entry is not null &&
        _timeProvider.GetUtcNow() - entry.CachedAt < maxAge
            ? entry
            : null;
}
