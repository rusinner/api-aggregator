namespace ApiAggregator.Api.ModelBinding;

// Marks an upper-bound date parameter: a bare date (no time) must cover that whole day,
// so "to=2026-01-31" includes items published at 2026-01-31T18:00Z.
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class EndOfDayWhenDateOnlyAttribute : Attribute;
