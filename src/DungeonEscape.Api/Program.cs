using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonEscape.Api.Endpoints;
using DungeonEscape.Api.Middleware;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Api.Services;
using DungeonEscape.Core.Generation;
using Microsoft.AspNetCore.Routing;

var builder = WebApplication.CreateBuilder(args);

// Framework request logs at Information include raw paths containing session capabilities.
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 8 * 1024);
builder.Services.AddOpenApi();
builder.AddGameDatabase();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<BadRequestHandler>();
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
builder.Services.AddHostedService<SessionExpiryService>();
builder.Services.AddOptions<GameSessionOptions>().BindConfiguration("Sessions")
    .Validate(options => options.MaximumSessions > 0 && options.IdleTimeout > TimeSpan.Zero
        && options.SweepInterval >= TimeSpan.FromSeconds(1), "Invalid game session limits.")
    .ValidateOnStart();

var app = builder.Build();

app.Use(async (context, next) =>
{
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    if (context.Request.Path.StartsWithSegments("/api/games"))
    {
        context.Response.Headers.CacheControl = "no-store";
    }

    await next(context);
});
app.UseExceptionHandler();
app.UseStatusCodePages(context => Results.Problem(statusCode: context.HttpContext.Response.StatusCode)
    .ExecuteAsync(context.HttpContext));
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapOpenApi();
app.MapGet("/health", () => TypedResults.Ok(new HealthResponse("ok"))).WithName("GetHealth");
app.MapCatalog();
app.MapGames();

app.Run();

internal sealed record HealthResponse(string Status);

public partial class Program;
