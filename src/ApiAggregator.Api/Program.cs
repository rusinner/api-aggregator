using System.Text.Json;
using System.Text.Json.Serialization;
using ApiAggregator.Api.Middleware;
using ApiAggregator.Api.ModelBinding;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Services;
using ApiAggregator.Infrastructure.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

// ── Web API ──
builder.Services
    .AddControllers(options =>
        // Inserted first so it wins over the default, local-time-zone DateTimeOffset binder.
        options.ModelBinderProviders.Insert(0, new UtcDateTimeOffsetModelBinderProvider()))
    .AddJsonOptions(options =>
        // Enums travel as readable strings ("success", "desc") in responses and in Swagger.
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase)));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
    options.SwaggerDoc("v1", new() { Title = "API Aggregator", Version = "v1" }));

// ── Error handling ──
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

// ── Aggregation ──
builder.Services.AddScoped<IAggregationService, AggregationService>();
builder.Services.AddInfrastructure();

// ── Health ──
builder.Services.AddHealthChecks();

var app = builder.Build();

app.UseExceptionHandler();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
