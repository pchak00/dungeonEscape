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
