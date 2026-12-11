using ApiAggregator.Core.Models;

namespace ApiAggregator.Core.Services;

// Applies the optional category and date-range filters to items from all sources.
// Pure and stateless, so it is trivially testable and safe to share.
public static class AggregatedItemFilter
{
    public static IEnumerable<AggregatedItem> Apply(IEnumerable<AggregatedItem> items, AggregationQuery query)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(query);

        if (!string.IsNullOrWhiteSpace(query.Category))
        {
            var category = query.Category.Trim();
            items = items.Where(item => string.Equals(item.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        // Lifted comparisons are false when Date is null, so undated items are excluded
        // once a date range is requested: we cannot claim they fall inside it.
        if (query.From is { } from)
        {
            items = items.Where(item => item.Date >= from);
        }

        if (query.To is { } to)
        {
            items = items.Where(item => item.Date <= to);
        }

        return items;
    }
}
