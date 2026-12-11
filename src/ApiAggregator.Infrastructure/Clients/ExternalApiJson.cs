using System.Text.Json;

namespace ApiAggregator.Infrastructure.Clients;

// Serializer settings for APIs that use snake_case JSON (OpenWeatherMap, GitHub).
// Cached once: JsonSerializerOptions instances are expensive to create.
internal static class ExternalApiJson
{
    public static readonly JsonSerializerOptions SnakeCase = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };
}
