using System.Collections.Concurrent;
using System.Net;
using System.Text;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using static DungeonEscape.Api.Tests.ApiTestSupport;

namespace DungeonEscape.Api.Tests;

public sealed class RequestProtectionTests
{
    [Fact]
    public async Task KestrelCapsTheRequestBodyAndProtectsPageAndPrivateResponses()
    {
        await using var host = new SqliteTestHost();
        host.UseKestrel(0);
        using HttpClient client = host.CreateClient();

        using HttpResponseMessage page = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("nosniff", Assert.Single(page.Headers.GetValues("X-Content-Type-Options")));
        Assert.Equal("no-referrer", Assert.Single(page.Headers.GetValues("Referrer-Policy")));
        string policy = Assert.Single(page.Headers.GetValues("Content-Security-Policy"));
        Assert.Contains("frame-ancestors 'none'", policy);
        Assert.Contains("script-src 'self'", policy);
        Assert.Empty(page.Headers.Server);
        Assert.False(page.Headers.Contains("Access-Control-Allow-Origin"));

        using var body = new StringContent("{\"playerName\":\"" + new string('a', 8192) +
            "\",\"dungeon\":{\"mode\":\"predefined\",\"dungeonId\":1}}", Encoding.UTF8, "application/json");
        using HttpResponseMessage oversized = await client.PostAsync("/api/games", body);
        await AssertProblem(oversized, HttpStatusCode.RequestEntityTooLarge, "invalid-request");

        GameSnapshot valid = await Create(client);
        using HttpResponseMessage history = await client.GetAsync(GamePath(valid, "/history"));
        Assert.True(history.Headers.CacheControl?.NoStore);
        Assert.Empty(await History(client, valid));
    }

    [Fact]
    public async Task EquivalentNoncanonicalCapabilityAndExcessiveHistoryOffsetAreRejected()
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        GameSnapshot session = await Create(client);
        const string base64Url = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
        string noncanonical = session.GameId[..^1] + base64Url[base64Url.IndexOf(session.GameId[^1]) + 1];
        using HttpResponseMessage unauthorized = await client.GetAsync($"/api/games/{noncanonical}/history");
        await AssertProblem(unauthorized, HttpStatusCode.NotFound, "game-not-found");
        Assert.True(unauthorized.Headers.CacheControl?.NoStore);

        using HttpResponseMessage excessive = await client.GetAsync(GamePath(session, "/history?offset=10001"));
        await AssertProblem(excessive, HttpStatusCode.BadRequest, "invalid-request");
        Assert.Empty(await History(client, session, "?offset=10000"));
    }

    [Fact]
    public async Task CreationRateLimitDoesNotThrottleAnExistingGameTurn()
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        GameSnapshot first = await Create(client, Easy);
        for (int i = 1; i < 16; i++)
        {
            await Create(client, Easy);
        }
        using HttpResponseMessage throttled = await Post(client, "/api/games", new CreateGameRequest("Explorer", Easy));
        await AssertProblem(throttled, HttpStatusCode.TooManyRequests, "rate-limit");
        Assert.NotNull(throttled.Headers.RetryAfter?.Delta);
        Assert.True(throttled.Headers.CacheControl?.NoStore);
        Assert.Equal(1, (await Move(client, first, Direction.Right)).Revision);
    }

    [Fact]
    public async Task RequestFailuresDoNotLogOrReturnTheCapabilityOrExceptionMessage()
    {
        using var logs = new CapturedLogs();
        var generator = new ThrowingGenerator();
        await using var storage = new SqliteTestHost();
        await using var host = storage.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Logging:LogLevel:Microsoft.AspNetCore"] = "Trace",
                ["Logging:Console:LogLevel:Microsoft.AspNetCore.Hosting.Diagnostics"] = "Trace"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddSingleton<ILoggerProvider>(logs);
                services.Replace(ServiceDescriptor.Singleton<IDungeonGenerator>(generator));
            });
        });
        using HttpClient client = host.CreateClient();
        GameSnapshot session = await Create(client, Easy);
        generator.Message = "private generator exception " + session.GameId;
        using HttpResponseMessage failed = await Post(client, GamePath(session, "/restart"), new RestartRequest(0));
        await AssertProblem(failed, HttpStatusCode.InternalServerError);
        Assert.True(failed.Headers.CacheControl?.NoStore);
        Assert.Equal("nosniff", Assert.Single(failed.Headers.GetValues("X-Content-Type-Options")));
        string problem = await failed.Content.ReadAsStringAsync();
        Assert.DoesNotContain(session.GameId, problem);
        Assert.DoesNotContain("private generator exception", problem);
        Assert.Contains(logs.Messages, entry => entry.Contains("Unhandled game request failed", StringComparison.Ordinal));
        Assert.DoesNotContain(logs.Messages, entry => entry.Contains(session.GameId, StringComparison.Ordinal));
        Assert.Equal(0, (await Read(client, session)).Revision);
    }

    private sealed class ThrowingGenerator : IDungeonGenerator
    {
        internal string? Message { get; set; }

        public Maze Generate(DungeonGeneration generation) =>
            Message is { } message ? throw new InvalidOperationException(message)
                : new ProceduralDungeonGenerator().Generate(generation);
    }

    private sealed class CapturedLogs : ILoggerProvider
    {
        internal ConcurrentQueue<string> Messages { get; } = new();
        public ILogger CreateLogger(string categoryName) => new CapturedLogger(Messages);
        public void Dispose() { }

        private sealed class CapturedLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) => messages.Enqueue(formatter(state, exception) + exception);
        }
    }
}
