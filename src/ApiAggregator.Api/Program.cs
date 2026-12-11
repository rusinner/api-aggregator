using System.Text.Json;
using System.Text.Json.Serialization;
using ApiAggregator.Api.Authentication;
using ApiAggregator.Api.Middleware;
using ApiAggregator.Api.ModelBinding;
using ApiAggregator.Api.Swagger;
using ApiAggregator.Core.Interfaces;
using ApiAggregator.Core.Services;
using ApiAggregator.Infrastructure.DependencyInjection;
using Microsoft.OpenApi;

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
{
    options.SwaggerDoc("v1", new() { Title = "API Aggregator", Version = "v1" });

    // Adds the Authorize button: paste the token from POST /api/auth/token once and Swagger
    // sends it with every secured request.
    options.AddSecurityDefinition(BearerSecurityOperationFilter.SchemeName, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        Description = "Access token from POST /api/auth/token.",
    });
    options.OperationFilter<BearerSecurityOperationFilter>();
});

// ── Authentication ──
builder.Services.AddJwtAuthentication(builder.Environment);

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

// No HTTPS redirection on purpose: API clients do not reliably follow redirects, and a bearer
// token sent over plain HTTP is already exposed before any redirect could happen. HTTPS is
// enforced where the app is hosted (an HTTPS-only endpoint or a TLS-terminating proxy).
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
