namespace ApiAggregator.Core.Statistics;

// One measured outgoing call, kept with its timestamp so recent windows can be analysed.
public sealed record RequestSample(DateTimeOffset Timestamp, TimeSpan Duration, bool Succeeded);
