using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ApiAggregator.Api.ModelBinding;

// Binds DateTimeOffset values and treats input without an explicit offset as UTC.
// The default binder assumes the server's local time zone, so the same request would
// filter differently depending on where the API is hosted.
public sealed class UtcDateTimeOffsetModelBinder(bool dateOnlyMeansEndOfDay) : IModelBinder
{
    private const string DateOnlyFormat = "yyyy-MM-dd";
    private const DateTimeStyles ParseStyles = DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal;

    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        ArgumentNullException.ThrowIfNull(bindingContext);

        var valueResult = bindingContext.ValueProvider.GetValue(bindingContext.ModelName);
        if (valueResult == ValueProviderResult.None)
        {
            return Task.CompletedTask;
        }

        bindingContext.ModelState.SetModelValue(bindingContext.ModelName, valueResult);

        var text = valueResult.FirstValue;
        if (string.IsNullOrWhiteSpace(text))
        {
            return Task.CompletedTask;
        }

        if (TryParse(text.Trim(), out var parsed))
        {
            bindingContext.Result = ModelBindingResult.Success(parsed);
        }
        else
        {
            bindingContext.ModelState.TryAddModelError(
                bindingContext.ModelName,
                $"The value '{text}' is not a valid date. Use ISO 8601, e.g. 2026-01-31 or 2026-01-31T10:00:00Z.");
        }

        return Task.CompletedTask;
    }

    private bool TryParse(string text, out DateTimeOffset value)
    {
        if (DateOnly.TryParseExact(text, DateOnlyFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            // TimeOnly.MaxValue is the last 100 ns tick of the day, so an inclusive "<=" comparison
            // is exactly "< start of next day". It also cannot overflow on 9999-12-31.
            var time = dateOnlyMeansEndOfDay ? TimeOnly.MaxValue : TimeOnly.MinValue;
            value = new DateTimeOffset(date.ToDateTime(time), TimeSpan.Zero);
            return true;
        }

        return DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, ParseStyles, out value);
    }
}
