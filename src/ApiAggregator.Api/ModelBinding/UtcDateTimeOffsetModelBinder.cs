using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ApiAggregator.Api.ModelBinding;

// Binds DateTimeOffset values and treats input without an explicit offset as UTC.
// The default binder assumes the server's local time zone, so the same request would
// filter differently depending on where the API is hosted.
public sealed class UtcDateTimeOffsetModelBinder : IModelBinder
{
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

        if (DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, ParseStyles, out var parsed))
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
}
