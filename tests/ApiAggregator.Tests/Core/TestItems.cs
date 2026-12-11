using ApiAggregator.Core.Models;

namespace ApiAggregator.Tests.Core;

// Builds AggregatedItem instances with only the fields a test cares about.
internal static class TestItems
{
    public static AggregatedItem Create(
        string title,
        string source = "TestSource",
        DateTimeOffset? date = null,
        string? category = null,
        string? description = null) =>
        new()
        {
            Source = source,
            Title = title,
            Date = date,
            Category = category,
            Description = description,
        };

    public static DateTimeOffset Day(int day) => new(2026, 1, day, 12, 0, 0, TimeSpan.Zero);
}
