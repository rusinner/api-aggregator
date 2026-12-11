using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Models;
using ApiAggregator.Infrastructure.Options;
using Microsoft.Extensions.Options;

namespace ApiAggregator.Infrastructure.Clients.OpenWeatherMap;

// Current weather for the requested city, mapped into a single aggregated item.
public sealed class OpenWeatherMapClient(HttpClient httpClient, IOptions<OpenWeatherMapOptions> options)
    : IExternalApiClient
{
    public const string SourceName = "OpenWeatherMap";

    private const string Category = "weather";
    private static readonly Uri CityPageBase = new("https://openweathermap.org/city/");

    private readonly OpenWeatherMapOptions _options = options.Value;

    public string Name => SourceName;

    public string? GetSkipReason(AggregationQuery query)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (string.IsNullOrWhiteSpace(_options.ApiKey))
        {
            return SkipReasons.ApiKeyNotConfigured;
        }

        return string.IsNullOrWhiteSpace(query.City) ? SkipReasons.CityRequired : null;
    }

    public async Task<IReadOnlyList<AggregatedItem>> FetchAsync(AggregationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        using var response = await httpClient.GetAsync(BuildRequestUri(query.City!), cancellationToken).ConfigureAwait(false);

        // 404 means the city is unknown: a valid empty answer, not a failing source.
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return [];
        }

        // The exception message carries only the status code, never the request URI with the key.
        response.EnsureSuccessStatusCode();

        var weather = await response.Content
            .ReadFromJsonAsync<OpenWeatherMapResponse>(ExternalApiJson.SnakeCase, cancellationToken)
            .ConfigureAwait(false);

        return [Map(weather ?? throw new InvalidDataException("OpenWeatherMap returned an empty body."))];
    }

    // OpenWeatherMap only accepts the key as a query parameter, so this URI must never be logged.
    private Uri BuildRequestUri(string city) =>
        new(
            $"data/2.5/weather?q={Uri.EscapeDataString(city)}&units=metric&appid={Uri.EscapeDataString(_options.ApiKey!)}",
            UriKind.Relative);

    private static AggregatedItem Map(OpenWeatherMapResponse weather)
    {
        var main = weather.Main ?? throw new InvalidDataException("OpenWeatherMap response has no 'main' section.");
        var condition = (weather.Weather is [var first, ..] ? first.Description : null) ?? "unknown conditions";
        var place = weather.Sys?.Country is { } country ? $"{weather.Name}, {country}" : weather.Name;
        var windSpeed = weather.Wind?.Speed ?? 0;

        return new AggregatedItem
        {
            Source = SourceName,
            Title = string.Create(CultureInfo.InvariantCulture, $"{place}: {main.Temp:0.#}°C, {condition}"),
            Description = string.Create(
                CultureInfo.InvariantCulture,
                $"Feels like {main.FeelsLike:0.#}°C, humidity {main.Humidity}%, wind {windSpeed:0.#} m/s."),
            Date = DateTimeOffset.FromUnixTimeSeconds(weather.Dt),
            Category = Category,
            Url = new Uri(CityPageBase, weather.Id.ToString(CultureInfo.InvariantCulture)),
            Extra = new Dictionary<string, object>
            {
                ["temperatureC"] = main.Temp,
                ["feelsLikeC"] = main.FeelsLike,
                ["humidityPercent"] = main.Humidity,
                ["windSpeedMs"] = windSpeed,
                ["condition"] = condition,
            },
        };
    }
}
