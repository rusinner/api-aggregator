using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace ApiAggregator.Api.ModelBinding;

// Routes every DateTimeOffset and DateTimeOffset? parameter to the UTC-assuming binder.
public sealed class UtcDateTimeOffsetModelBinderProvider : IModelBinderProvider
{
    private static readonly UtcDateTimeOffsetModelBinder Binder = new();

    public IModelBinder? GetBinder(ModelBinderProviderContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Metadata.UnderlyingOrModelType == typeof(DateTimeOffset) ? Binder : null;
    }
}
