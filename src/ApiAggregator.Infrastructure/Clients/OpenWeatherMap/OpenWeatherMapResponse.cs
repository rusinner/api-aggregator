namespace ApiAggregator.Infrastructure.Clients.OpenWeatherMap;

// Subset of the OpenWeatherMap "current weather" response that we map; kept internal so
// the external shape never leaks past the client.
internal sealed record OpenWeatherMapResponse(
    int Id,
    string? Name,
    long Dt,
    IReadOnlyList<OpenWeatherMapCondition>? Weather,
    OpenWeatherMapMain? Main,
    OpenWeatherMapWind? Wind,
    OpenWeatherMapSys? Sys);

internal sealed record OpenWeatherMapCondition(string? Main, string? Description);

internal sealed record OpenWeatherMapMain(double Temp, double FeelsLike, int Humidity);

internal sealed record OpenWeatherMapWind(double Speed);

internal sealed record OpenWeatherMapSys(string? Country);
