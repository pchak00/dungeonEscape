using System.Net;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static DungeonEscape.Api.Tests.ApiTestSupport;

namespace DungeonEscape.Api.Tests;

public sealed class SessionTests : IAsyncLifetime
{
    private readonly SqliteTestHost host = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => host.DisposeAsync().AsTask();

    [Fact]
    public async Task GamesWithTheSameSeedHaveIndependentProgress()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot first = await Create(client, Easy, "First", PathfindingAlgorithm.AStar);
        GameSnapshot second = await Create(client, Easy, "Second", PathfindingAlgorithm.AStar);

        Assert.Matches("^[a-zA-Z0-9_-]{43}$", first.GameId);
        Assert.NotEqual(first.GameId, second.GameId);
        Assert.Equal(first.Walls, second.Walls);
        Assert.Equal(first.RemainingKeys, second.RemainingKeys);
        Assert.Equal(first.Guards, second.Guards);
        Assert.Equal(first.GroundPowerUps, second.GroundPowerUps);
        Assert.Equal(PathfindingAlgorithm.AStar, first.Pathfinding);
        Assert.Equal(-317, first.Seed);

        GameSnapshot moved = await Move(client, first, Direction.Right);
        Assert.Equal(1, moved.Revision);
        Assert.Equal(1, moved.TurnCount);
        Assert.NotEqual(first.Player.Position, moved.Player.Position);

        GameSnapshot independent = await Read(client, second);
        Assert.Equal(second.Player, independent.Player);
        Assert.Equal(second.Guards, independent.Guards);
        Assert.Equal(second.Inventory, independent.Inventory);
        Assert.Equal(second.GroundPowerUps, independent.GroundPowerUps);
        Assert.Equal(0, independent.Revision);
        Assert.Equal(0, independent.TurnCount);
    }

    [Fact]
    public async Task ConcurrentMatchingRequestsApplyExactlyOneTurnAndOtherCopiesAreStale()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot game = await Create(client, Easy);
        HttpResponseMessage[] responses = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Post(client, GamePath(game, "/move"), new MoveRequest(Direction.Right, game.Revision))));
        try
        {
            GameSnapshot accepted = await ReadSnapshot(Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK));
            foreach (HttpResponseMessage rejected in responses.Where(r => r.StatusCode != HttpStatusCode.OK))
            {
                await AssertProblem(rejected, HttpStatusCode.Conflict, "stale-revision");
            }

            GameSnapshot current = await Read(client, game);
            Assert.Equal(1, current.Revision);
            Assert.Equal(1, current.TurnCount);
            Assert.Equal(accepted.Player, current.Player);
            Assert.Equal(accepted.Guards, current.Guards);
        }
        finally
        {
            foreach (HttpResponseMessage response in responses)
            {
                response.Dispose();
            }
        }
    }

    [Fact]
    public async Task SlowOperationDoesNotBlockAnActionInAnotherSession()
    {
        using var generator = new BlockingGenerator();
        using WebApplicationFactory<Program> isolatedHost = host.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<IDungeonGenerator>(generator))));
        using HttpClient client = isolatedHost.CreateClient();
        GameSnapshot slow = await Create(client, Easy);
        GameSnapshot fast = await Create(client, Easy with { Seed = 18 });
        generator.Block();

        Task<HttpResponseMessage> waiting = Task.Run(() =>
            Post(client, GamePath(slow, "/restart"), new RestartRequest(slow.Revision)));
        try
        {
            await generator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            using HttpResponseMessage response = await Post(client, GamePath(fast, "/restart"), new RestartRequest(fast.Revision))
                .WaitAsync(TimeSpan.FromSeconds(5));
            Assert.Equal(1, (await ReadSnapshot(response)).Revision);
        }
        finally
        {
            generator.Release();
            using HttpResponseMessage response = await waiting.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Equal(1, (await ReadSnapshot(response)).Revision);
        }
    }

    [Fact]
    public async Task DeleteChecksRevisionAndRemovesTheSession()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot game = await Create(client);
        using HttpResponseMessage stale = await client.DeleteAsync(GamePath(game, "?expectedRevision=1"));
        await AssertProblem(stale, HttpStatusCode.Conflict, "stale-revision");

        using HttpResponseMessage deleted = await client.DeleteAsync(GamePath(game, "?expectedRevision=0"));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using HttpResponseMessage missing = await client.GetAsync(GamePath(game));
        await AssertProblem(missing, HttpStatusCode.NotFound, "game-not-found");

        using HttpResponseMessage unknown = await Post(client, "/api/games/unknown/move", new MoveRequest(Direction.Right, 0));
        await AssertProblem(unknown, HttpStatusCode.NotFound, "game-not-found");
        using HttpResponseMessage listing = await client.GetAsync("/api/games");
        await AssertProblem(listing, HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task IdleEvictionReclaimsCapacityWithoutExpiringTheDurableGame()
    {
        var clock = new ManualClock();
        using var databaseHost = new SqliteTestHost();
        using WebApplicationFactory<Program> limitedHost = databaseHost.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sessions:MaximumSessions"] = "1",
                ["Sessions:IdleTimeout"] = "00:01:00",
                ["Sessions:DurableRetention"] = "00:02:00"
            }));
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        });
        using HttpClient client = limitedHost.CreateClient();
        GameSnapshot first = await Create(client);

        using HttpResponseMessage full = await Post(client, "/api/games", new CreateGameRequest("Another", Cellar));
        await AssertProblem(full, HttpStatusCode.ServiceUnavailable, "session-capacity");

        clock.Advance(TimeSpan.FromSeconds(50));
        GameSnapshot accessed = await Read(client, first);
        Assert.Equal(clock.GetUtcNow(), accessed.LastAccessedAt);
        Assert.Equal(first.CreatedAt, accessed.CreatedAt);
        clock.Advance(TimeSpan.FromSeconds(15));
        Assert.Equal(0, (await Read(client, first)).Revision);

        clock.Advance(TimeSpan.FromMinutes(1));
        GameSnapshot next = await Create(client);
        Assert.NotEqual(first.GameId, next.GameId);
        using HttpResponseMessage deleted = await client.DeleteAsync(GamePath(next, "?expectedRevision=0"));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        GameSnapshot reloaded = await Read(client, first);
        Assert.Equal(first.Player, reloaded.Player);
        Assert.Equal(first.Revision, reloaded.Revision);
        Assert.Equal(first.RunId, reloaded.RunId);

        clock.Advance(TimeSpan.FromMinutes(2));
        using HttpResponseMessage expired = await client.GetAsync(GamePath(first));
        await AssertProblem(expired, HttpStatusCode.NotFound, "game-not-found");
        await Create(client);
    }

    [Fact]
    public async Task DurableSweepKeepsARequestThatWasAdmittedBeforeExpiration()
    {
        var clock = new ManualClock();
        using var generator = new BlockingGenerator();
        using WebApplicationFactory<Program> limitedHost = host.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sessions:IdleTimeout"] = "00:00:01",
                ["Sessions:DurableRetention"] = "00:00:02",
                ["Sessions:SweepInterval"] = "00:00:01"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock));
                services.Replace(ServiceDescriptor.Singleton<IDungeonGenerator>(generator));
            });
        });
        using HttpClient client = limitedHost.CreateClient();
        GameSnapshot active = await Create(client, Easy);
        GameSnapshot idle = await Create(client);
        clock.Advance(TimeSpan.FromSeconds(1));
        generator.Block();

        Task<HttpResponseMessage> action = Task.Run(() =>
            Post(client, GamePath(active, "/restart"), new RestartRequest(active.Revision)));
        try
        {
            await generator.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            clock.Advance(TimeSpan.FromSeconds(2));
            using var connection = SqliteTestQueries.Open(host);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
            while (SqliteTestQueries.Scalar<long>(connection, "SELECT count(*) FROM GameSessions WHERE TokenHash = $hash",
                ("$hash", SqliteTestQueries.TokenHash(idle))) != 0)
            {
                await Task.Delay(25, timeout.Token);
            }
            Assert.Equal(1L, SqliteTestQueries.Scalar<long>(connection, "SELECT count(*) FROM GameSessions WHERE TokenHash = $hash",
                ("$hash", SqliteTestQueries.TokenHash(active))));
        }
        finally
        {
            generator.Release();
        }

        using HttpResponseMessage response = await action.WaitAsync(TimeSpan.FromSeconds(10));
        GameSnapshot committed = await ReadSnapshot(response);
        Assert.Equal(clock.GetUtcNow(), committed.LastAccessedAt);
        Assert.Equal(active.Revision + 1, (await Read(client, committed)).Revision);
    }

    [Fact]
    public async Task ConcurrentCreatesNeverExceedTheSessionCapacity()
    {
        using WebApplicationFactory<Program> limitedHost = host.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sessions:MaximumSessions"] = "2"
            })));
        using HttpClient client = limitedHost.CreateClient();
        HttpResponseMessage[] results = await Task.WhenAll(Enumerable.Range(0, 8).Select(i =>
            Post(client, "/api/games", new CreateGameRequest("Explorer " + i, Easy))));
        try
        {
            Assert.Equal(2, results.Count(response => response.StatusCode == HttpStatusCode.Created));
            foreach (HttpResponseMessage response in results.Where(response => response.StatusCode != HttpStatusCode.Created))
            {
                await AssertProblem(response, HttpStatusCode.ServiceUnavailable, "session-capacity");
            }
            using var connection = SqliteTestQueries.Open(host);
            Assert.Equal(2L, SqliteTestQueries.Scalar<long>(connection, "SELECT count(*) FROM GameSessions"));
        }
        finally
        {
            foreach (HttpResponseMessage result in results)
            {
                result.Dispose();
            }
        }
    }

    [Fact]
    public async Task ConcurrentDeleteAndMoveCanOnlyApplyOneRevision()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot initial = await Create(client);
        using var start = new Barrier(2);
        Task<HttpResponseMessage> delete = Task.Run(async () =>
        {
            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(5)));
            return await client.DeleteAsync(GamePath(initial, "?expectedRevision=0"));
        });
        Task<HttpResponseMessage> move = Task.Run(async () =>
        {
            Assert.True(start.SignalAndWait(TimeSpan.FromSeconds(5)));
            return await Post(client, GamePath(initial, "/move"), new MoveRequest(Direction.Right, 0));
        });

        using HttpResponseMessage deletion = await delete;
        using HttpResponseMessage movement = await move;
        if (deletion.StatusCode == HttpStatusCode.NoContent)
        {
            await AssertProblem(movement, HttpStatusCode.NotFound, "game-not-found");
            using HttpResponseMessage missing = await client.GetAsync(GamePath(initial));
            await AssertProblem(missing, HttpStatusCode.NotFound, "game-not-found");
        }
        else
        {
            await AssertProblem(deletion, HttpStatusCode.Conflict, "stale-revision");
            Assert.Equal(1, (await ReadSnapshot(movement)).Revision);
            Assert.Equal(1, (await Read(client, initial)).Revision);
        }
    }

    private sealed class BlockingGenerator : IDungeonGenerator, IDisposable
    {
        private readonly ProceduralDungeonGenerator inner = new();
        private readonly ManualResetEventSlim release = new();
        private volatile bool blocked;

        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal void Block() => blocked = true;
        internal void Release() => release.Set();

        public Maze Generate(DungeonGeneration generation)
        {
            if (blocked && generation.Seed == Easy.Seed)
            {
                Entered.TrySetResult();
                if (!release.Wait(TimeSpan.FromSeconds(15)))
                {
                    throw new TimeoutException("The test did not release the slow generator.");
                }
            }

            return inner.Generate(generation);
        }

        public void Dispose() => release.Dispose();
    }

    private sealed class ManualClock : TimeProvider
    {
        private long elapsedTicks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(Interlocked.Read(ref elapsedTicks));
        internal void Advance(TimeSpan amount) => Interlocked.Add(ref elapsedTicks, amount.Ticks);
    }
}
