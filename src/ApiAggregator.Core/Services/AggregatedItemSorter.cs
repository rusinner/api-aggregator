using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Services;

// Sorts items from all sources by the requested field and direction.
// Title is always the tie-breaker so equal keys produce a stable, predictable order.
public static class AggregatedItemSorter
{
    // Ordinal comparison keeps the order identical regardless of the server's culture.
    private static readonly StringComparer TextComparer = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<AggregatedItem> Sort(IEnumerable<AggregatedItem> items, AggregationQuery query)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);

        var descending = query.Order == SortOrder.Desc;

        var ordered = query.SortBy switch
        {
            SortField.Date => OrderByDate(items, descending),
            SortField.Title => OrderBy(items, item => item.Title, TextComparer, descending),
            SortField.Source => OrderBy(items, item => item.Source, TextComparer, descending),
            SortField.Relevance => OrderBy(items, item => RelevanceScorer.Score(item, query.Query), Comparer<int>.Default, descending),
            _ => throw new ArgumentOutOfRangeException(nameof(query), query.SortBy, "Unsupported sort field."),
        };

        return ordered.ThenBy(item => item.Title, TextComparer).ToList();
    }

    // Undated items always go last, in both directions: they are the least useful
    // when the caller asks for chronological order.
    private static IOrderedEnumerable<AggregatedItem> OrderByDate(IEnumerable<AggregatedItem> items, bool descending)
    {
        var datedFirst = items.OrderBy(item => item.Date is null);
        return descending
            ? datedFirst.ThenByDescending(item => item.Date)
            : datedFirst.ThenBy(item => item.Date);
    }

    private static IOrderedEnumerable<AggregatedItem> OrderBy<TKey>(
        IEnumerable<AggregatedItem> items,
        Func<AggregatedItem, TKey> keySelector,
        IComparer<TKey> comparer,
        bool descending) =>
        descending
            ? items.OrderByDescending(keySelector, comparer)
            : items.OrderBy(keySelector, comparer);
}
