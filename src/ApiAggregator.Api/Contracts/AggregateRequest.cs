using System.ComponentModel.DataAnnotations;
using ApiAggregator.Api.ModelBinding;
using ApiAggregator.Core.Models;
using Microsoft.AspNetCore.Mvc;

namespace ApiAggregator.Api.Contracts;

// Query-string contract of GET /api/aggregate. [ApiController] turns any binding or
// validation error here into a 400 ValidationProblemDetails before the action runs.
public sealed class AggregateRequest : IValidatableObject
{
    // Explicit names keep the public contract (and Swagger) lower camel case, and let
    // validation errors use the same keys the caller sent.
    private const string QueryName = "query";
    private const string CityName = "city";
    private const string CategoryName = "category";
    private const string FromName = "from";
    private const string ToName = "to";
    private const string SortByName = "sortBy";
    private const string OrderName = "order";

    // Upper bounds keep oversized input away from the external APIs and the cache keys.
    private const int MaxQueryLength = 200;
    private const int MaxCityLength = 100;
    private const int MaxCategoryLength = 50;

    [FromQuery(Name = QueryName)]
    [StringLength(MaxQueryLength)]
    public string? Query { get; set; }

    [FromQuery(Name = CityName)]
    [StringLength(MaxCityLength)]
    public string? City { get; set; }

    [FromQuery(Name = CategoryName)]
    [StringLength(MaxCategoryLength)]
    public string? Category { get; set; }

    [FromQuery(Name = FromName)]
    public DateTimeOffset? From { get; set; }

    [FromQuery(Name = ToName)]
    [EndOfDayWhenDateOnly]
    public DateTimeOffset? To { get; set; }

    // Undefined values (including numbers such as "7") are rejected by the framework's enum binder.
    [FromQuery(Name = SortByName)]
    public SortField SortBy { get; set; } = SortField.Date;

    [FromQuery(Name = OrderName)]
    public SortOrder Order { get; set; } = SortOrder.Desc;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (string.IsNullOrWhiteSpace(Query) && string.IsNullOrWhiteSpace(City))
        {
            yield return new ValidationResult("Provide at least one of 'query' or 'city'.", [QueryName, CityName]);
        }

        if (From > To)
        {
            yield return new ValidationResult("'from' must not be later than 'to'.", [FromName, ToName]);
        }
    }

    public AggregationQuery ToQuery() => new()
    {
        Query = NormalizeText(Query),
        City = NormalizeText(City),
        Category = NormalizeText(Category),
        From = From,
        To = To,
        SortBy = SortBy,
        Order = Order,
    };

    private static string? NormalizeText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
