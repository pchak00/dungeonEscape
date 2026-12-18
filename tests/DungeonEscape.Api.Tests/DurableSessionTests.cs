using System.Net;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static DungeonEscape.Api.Tests.ApiTestSupport;
using static DungeonEscape.Api.Tests.SqliteTestQueries;

namespace DungeonEscape.Api.Tests;

public sealed class DurableSessionTests
{
    [Fact]
    public async Task HostRestartRestoresProgressAndRejectsAnOldRevision()
    {
        await using var storage = new SqliteTestHost();
        GameSnapshot saved;
        GameSnapshot initial;
        using (var first = new SqliteTestHost(storage.ConnectionString))
        using (HttpClient client = first.CreateClient())
        {
            initial = await Create(client, Easy);
            using SqliteConnection connection = Open(storage);
            Assert.Equal(1, connection.Scalar<long>("SELECT count(*) FROM __EFMigrationsHistory"));
            Assert.Equal(TokenHash(initial), connection.Scalar<string>("SELECT TokenHash FROM GameSessions"));
            string snapshot = connection.Scalar<string>("SELECT Snapshot FROM GameSessions");
            Assert.DoesNotContain(initial.GameId, snapshot);
            Assert.Equal(initial.Seed, GameStateJson.Deserialize(snapshot, 49).GenerationSeed);
            Assert.Equal(1, connection.Scalar<long>("SELECT SnapshotVersion FROM GameSessions"));

            saved = await Play(client, initial, "ddssssdddd");
            Assert.True(saved.CollectedKeys > 0);
            Cell wall = saved.Walls[0];
            if (saved.Inventory.Single(item => item.Type == StoredPowerUpType.RemoveWall).Count == 0)
            {
                var breaker = saved.GroundPowerUps.First(item => item.Type == "RemoveWall");
                saved = await GameEndpointTests.WalkTo(client, saved, breaker.Position);
            }
            using HttpResponseMessage removal = await Post(client, GamePath(saved, "/powerups"),
                new PowerUpRequest(StoredPowerUpType.RemoveWall, saved.Revision, Target: wall));
            saved = await ReadSnapshot(removal);
            Assert.DoesNotContain(wall, saved.Walls);

            if (saved.Inventory.Single(item => item.Type == StoredPowerUpType.StunGuard).Count == 0)
            {
                var stun = saved.GroundPowerUps.First(item => item.Type == "StunGuard");
                saved = await GameEndpointTests.WalkTo(client, saved, stun.Position);
            }
            using HttpResponseMessage stunResponse = await Post(client, GamePath(saved, "/powerups"),
                new PowerUpRequest(StoredPowerUpType.StunGuard, saved.Revision, GuardId: saved.Guards[0].Id));
            saved = await ReadSnapshot(stunResponse);
            Assert.Equal(4, saved.Guards[0].StunTurnsRemaining);
        }

        using (var second = new SqliteTestHost(storage.ConnectionString))
        using (HttpClient client = second.CreateClient())
        {
            GameSnapshot restored = await Read(client, saved);
            Assert.Equal(saved.RunId, restored.RunId);
            Assert.Equal(saved.Revision, restored.Revision);
            Assert.Equal(saved.Player, restored.Player);
            Assert.Equal(saved.Seed, restored.Seed);
            Assert.Equal(saved.Difficulty, restored.Difficulty);
            Assert.Equal(saved.Pathfinding, restored.Pathfinding);
            Assert.Equal(saved.Guards, restored.Guards);
            Assert.Equal(saved.Walls, restored.Walls);
            Assert.Equal(saved.Inventory, restored.Inventory);
            Assert.Equal(saved.RemainingKeys, restored.RemainingKeys);
            Assert.Equal(saved.CollectedKeys, restored.CollectedKeys);
            Assert.Equal(saved.GroundPowerUps, restored.GroundPowerUps);
            Assert.Equal(saved.TurnCount, restored.TurnCount);
            Assert.Equal(saved.Events, restored.Events);

            using HttpResponseMessage stale = await Post(client, GamePath(initial, "/move"), new MoveRequest(Direction.Right, 0));
            await AssertProblem(stale, HttpStatusCode.Conflict, "stale-revision");

            using HttpResponseMessage restart = await Post(client, GamePath(restored, "/restart"), new RestartRequest(restored.Revision));
            GameSnapshot restarted = await ReadSnapshot(restart);
            Assert.NotEqual(initial.RunId, restarted.RunId);
            Assert.Equal(initial.Walls, restarted.Walls);
            Assert.Equal(initial.Guards, restarted.Guards);
            Assert.Equal(initial.Player.Lives, restarted.Player.Lives);
            Assert.Equal(0, restarted.TurnCount);

            using var third = new SqliteTestHost(storage.ConnectionString);
            using HttpClient afterRestart = third.CreateClient();
            Assert.Equal(restarted.RunId, (await Read(afterRestart, restarted)).RunId);
        }
    }

    [Fact]
    public async Task WraithCadenceAndSentinelStateRestoreFromTheSavedEngineAggregate()
    {
        await using var storage = new SqliteTestHost();
        GameSnapshot state;
        using (var first = new SqliteTestHost(storage.ConnectionString))
        using (HttpClient client = first.CreateClient())
        {
            state = await Create(client, new DungeonSelection(DungeonMode.Procedural, Difficulty: Difficulty.Normal, Seed: 317));
            Direction firstMove = state.Walls.Contains(new Cell(1, 2)) ? Direction.Down : Direction.Right;
            state = await Move(client, state, firstMove);
        }

        using SqliteConnection connection = Open(storage);
        GameState before = GameStateJson.Deserialize(connection.Scalar<string>("SELECT Snapshot FROM GameSessions"), 49);
        Guard wraith = Assert.Single(before.Maze.Guards, guard => guard.Type == EnemyType.Wraith);
        Guard sentinel = Assert.Single(before.Maze.Guards, guard => guard.Type == EnemyType.Sentinel);
        Assert.True(wraith.SkipNextEligibleTurn);
        Assert.Equal(1, sentinel.PatrolIndex);

        using var second = new SqliteTestHost(storage.ConnectionString);
        using HttpClient resumed = second.CreateClient();
        Direction retreat = before.Maze.Player!.Location.Row == 1 ? Direction.Left : Direction.Up;
        GameSnapshot advanced = await Move(resumed, state, retreat);
        Assert.Equal(state.Revision + 1, advanced.Revision);
        GameState after = GameStateJson.Deserialize(connection.Scalar<string>("SELECT Snapshot FROM GameSessions"), 49);
        Guard secondWraith = Assert.Single(after.Maze.Guards, guard => guard.Type == EnemyType.Wraith);
        Assert.False(secondWraith.SkipNextEligibleTurn);
        Assert.Equal(wraith.Location, secondWraith.Location);
    }

    [Fact]
    public async Task CapturesAndTurnStatisticsPersistUntilAFullReset()
    {
        await using var storage = new SqliteTestHost();
        GameSnapshot captured;
        using (var first = new SqliteTestHost(storage.ConnectionString))
        using (HttpClient client = first.CreateClient())
        {
            captured = await Play(client, await Create(client), "sss");
            Assert.Equal(1, captured.CaptureCount);
            Assert.Equal(3, captured.TurnCount);
        }

        using var second = new SqliteTestHost(storage.ConnectionString);
        using HttpClient resumed = second.CreateClient();
        GameSnapshot twice = await Play(resumed, captured, "sss");
        Assert.Equal(captured.RunId, twice.RunId);
        Assert.Equal(2, twice.CaptureCount);
        Assert.Equal(6, twice.TurnCount);
        GameSnapshot reset = await Play(resumed, twice, "sss");
        Assert.Equal(9, reset.Revision);
        Assert.Equal(0, reset.TurnCount);
        Assert.Equal(0, reset.CaptureCount);
        Assert.NotEqual(twice.RunId, reset.RunId);
        Assert.Empty(await History(resumed, reset));
    }

    [Theory]
    [InlineData("UPDATE GameSessions SET Snapshot = '{broken'")]
    [InlineData("UPDATE GameSessions SET SnapshotVersion = 999")]
    public async Task UnreadableSnapshotIsReportedWithoutDeletingOrRegeneratingIt(string corruption)
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        GameSnapshot initial = await Create(client);
        using SqliteConnection connection = Open(host);
        connection.Execute(corruption);
        string saved = connection.Scalar<string>("SELECT Snapshot FROM GameSessions");

        using HttpResponseMessage response = await client.GetAsync(GamePath(initial));
        await AssertProblem(response, HttpStatusCode.Conflict, "snapshot-unavailable");
        using HttpResponseMessage move = await Post(client, GamePath(initial, "/move"), new MoveRequest(Direction.Right, 0));
        await AssertProblem(move, HttpStatusCode.Conflict, "snapshot-unavailable");
        Assert.Equal(saved, connection.Scalar<string>("SELECT Snapshot FROM GameSessions"));
        Assert.Equal(0, connection.Scalar<long>("SELECT Revision FROM GameSessions"));
    }

    [Fact]
    public async Task DatabaseRejectsACompetingWriterAfterTheEngineLoadedItsRevision()
    {
        await using var storage = new SqliteTestHost();
        using var blocker = new RestartBlocker();
        using var first = new SqliteTestHost(storage.ConnectionString);
        using var blockedHost = first.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.Replace(ServiceDescriptor.Singleton<IDungeonGenerator>(blocker))));
        using HttpClient left = blockedHost.CreateClient();
        GameSnapshot state = await Create(left, Easy);
        using var second = new SqliteTestHost(storage.ConnectionString);
        using HttpClient right = second.CreateClient();
        blocker.Block = true;
        Task<HttpResponseMessage> pending = Task.Run(() =>
            Post(left, GamePath(state, "/restart"), new RestartRequest(state.Revision)));

        try
        {
            await blocker.Entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            GameSnapshot accepted = await Move(right, state, Direction.Right);
            Assert.Equal(1, accepted.Revision);
        }
        finally
        {
            blocker.Release.Set();
            using HttpResponseMessage rejected = await pending.WaitAsync(TimeSpan.FromSeconds(10));
            await AssertProblem(rejected, HttpStatusCode.Conflict, "stale-revision");
        }

        GameSnapshot current = await Read(left, state);
        Assert.Equal(1, current.TurnCount);
        Assert.Equal(state.RunId, current.RunId);
        Assert.NotEqual(state.Player.Position, current.Player.Position);
    }

    private sealed class RestartBlocker : IDungeonGenerator, IDisposable
    {
        internal volatile bool Block;
        internal ManualResetEventSlim Release { get; } = new();
        internal TaskCompletionSource Entered { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Maze Generate(DungeonGeneration generation)
        {
            if (Block)
            {
                Entered.TrySetResult();
                if (!Release.Wait(TimeSpan.FromSeconds(15)))
                {
                    throw new TimeoutException("The test did not release the generator.");
                }
            }
            return new ProceduralDungeonGenerator().Generate(generation);
        }

        public void Dispose() => Release.Dispose();
    }
}
