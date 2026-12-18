using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonEscape.Api.Endpoints;
using DungeonEscape.Api.Middleware;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Api.Services;
using DungeonEscape.Core.Generation;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Routing;

var builder = WebApplication.CreateBuilder(args);

RequestProtection.ConfigureLogging(builder);
RequestProtection.AddRequestLimits(builder);
builder.Services.AddOpenApi();
builder.AddGameDatabase();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestHandler>();
builder.Services.AddExceptionHandler<PersistenceErrorHandler>();
builder.Services.AddExceptionHandler<UnhandledRequestErrorHandler>();
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = true);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.RespectRequiredConstructorParameters = true;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
});

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<IDungeonGenerator, ProceduralDungeonGenerator>();
builder.Services.AddSingleton<GameEngineFactory>();
builder.Services.AddSingleton<GameSessionManager>();
builder.Services.AddSingleton<CompletedRuns>();
builder.Services.AddHostedService<SessionExpiryService>();
builder.Services.AddOptions<GameSessionOptions>().BindConfiguration("Sessions")
    .Validate(options => options.MaximumSessions > 0 && options.IdleTimeout > TimeSpan.Zero
        && options.DurableRetention >= options.IdleTimeout
        && options.SweepInterval >= TimeSpan.FromSeconds(1), "Invalid game session limits.")
    .ValidateOnStart();

var app = builder.Build();

string? knownProxy = app.Configuration["ReverseProxy:KnownProxy"];
if (!string.IsNullOrWhiteSpace(knownProxy))
{
    if (!IPAddress.TryParse(knownProxy, out IPAddress? proxyAddress))
    {
        throw new InvalidOperationException("ReverseProxy:KnownProxy must be an IP address.");
    }

    var forwardedHeaders = new ForwardedHeadersOptions
    {
        ForwardedHeaders = ForwardedHeaders.XForwardedProto,
        ForwardLimit = 1
    };
    forwardedHeaders.KnownIPNetworks.Clear();
    forwardedHeaders.KnownProxies.Clear();
    forwardedHeaders.KnownProxies.Add(proxyAddress);
    app.UseForwardedHeaders(forwardedHeaders);
}

RequestProtection.UseResponseHeaders(app);
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}
app.UseExceptionHandler();
app.UseStatusCodePages(context =>
{
    int status = context.HttpContext.Response.StatusCode;
    IResult problem = status is StatusCodes.Status413PayloadTooLarge or StatusCodes.Status415UnsupportedMediaType
        ? BadRequestHandler.InvalidRequest(status)
        : Results.Problem(statusCode: status);
    return problem.ExecuteAsync(context.HttpContext);
});
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseRateLimiter();

if (app.Configuration.GetValue("OpenApi:Enabled", app.Environment.IsDevelopment()))
{
    app.MapOpenApi();
}
app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("ok"))).WithName("GetHealth");
app.MapCatalog();
app.MapGames();
app.MapLeaderboard();

await app.MigrateGameDatabaseAsync();

app.Run();

internal sealed record HealthResponse(string Status);

public partial class Program;
