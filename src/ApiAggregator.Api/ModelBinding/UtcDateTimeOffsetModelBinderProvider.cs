using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ModelBinding.Metadata;

namespace ApiAggregator.Api.ModelBinding;

// Routes every DateTimeOffset and DateTimeOffset? parameter to the UTC-assuming binder,
// choosing the end-of-day variant for properties marked with EndOfDayWhenDateOnly.
public sealed class UtcDateTimeOffsetModelBinderProvider : IModelBinderProvider
{
    private static readonly UtcDateTimeOffsetModelBinder StartOfDayBinder = new(dateOnlyMeansEndOfDay: false);
    private static readonly UtcDateTimeOffsetModelBinder EndOfDayBinder = new(dateOnlyMeansEndOfDay: true);

    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Metadata.UnderlyingOrModelType != typeof(DateTimeOffset))
        {
            return null;
        }

        return IsMarkedEndOfDay(context.Metadata) ? EndOfDayBinder : StartOfDayBinder;
    }

    private static bool IsMarkedEndOfDay(ModelMetadata metadata) =>
        metadata is DefaultModelMetadata { Attributes: var attributes } &&
        attributes.Attributes.OfType<EndOfDayWhenDateOnlyAttribute>().Any();
}
