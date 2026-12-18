using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging.Console;

namespace DungeonEscape.Api.Middleware;

internal static class RequestProtection
{
    internal const string GameCreationPolicy = "game-creation";

    internal static void AddRequestLimits(WebApplicationBuilder builder)
    {
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.AddServerHeader = false;
            options.Limits.MaxRequestBodySize = 8 * 1024;
        });

        builder.Services.AddRateLimiter(options =>
        {
            // Use two fixed partitions. Tokens, hosts, and forwarded IP headers never become limiter keys.
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                context.Request.Path.StartsWithSegments("/api")
                    ? RateLimitPartition.GetConcurrencyLimiter("api", _ => new ConcurrencyLimiterOptions { PermitLimit = 64 })
                    : RateLimitPartition.GetNoLimiter("other"));
            options.AddFixedWindowLimiter(GameCreationPolicy, limiter =>
            {
                limiter.PermitLimit = 16;
                limiter.Window = TimeSpan.FromMinutes(1);
            });
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = async (context, _) =>
            {
                HttpContext http = context.HttpContext;
                if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out TimeSpan retryAfter))
                {
                    http.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
                }

                await Results.Problem(statusCode: StatusCodes.Status429TooManyRequests,
                    detail: "The server is handling too many requests. Try again shortly.",
                    extensions: new Dictionary<string, object?> { ["code"] = "rate-limit" }).ExecuteAsync(http);
            };
        });
    }

    internal static void UseResponseHeaders(WebApplication app)
    {
        app.Use((context, next) =>
        {
            // Error handling may clear headers before writing a Problem Details response.
            context.Response.OnStarting(() =>
            {
                var headers = context.Response.Headers;
                headers["Referrer-Policy"] = "no-referrer";
                headers["X-Content-Type-Options"] = "nosniff";
                headers["X-Frame-Options"] = "DENY";
                headers["Content-Security-Policy"] = "default-src 'none'; script-src 'self'; style-src 'self'; "
                    + "connect-src 'self'; img-src 'self'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
                if (context.Request.Path.StartsWithSegments("/api/games"))
                {
                    headers.CacheControl = "no-store";
                }

                return Task.CompletedTask;
            });
            return next(context);
        });
    }
}
