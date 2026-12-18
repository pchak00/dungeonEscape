using System.Net;
using System.Text.Json;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using Microsoft.Data.Sqlite;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using static DungeonEscape.Api.Tests.ApiTestSupport;
using static DungeonEscape.Api.Tests.SqliteTestQueries;

namespace DungeonEscape.Api.Tests;

public sealed class RunAndLeaderboardTests
{
    private const string EscapeRoute = "ddssssddddwwddssssssaa";

    [Fact]
    public async Task RejectedActionsAndFailedWritesLeaveTheCommittedStateUnchanged()
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        GameSnapshot initial = await Create(client);
        using SqliteConnection connection = Open(host);
        const string durableFields = "SELECT Snapshot || Revision || LastAccessedUtc || LastUpdatedUtc || TurnCount FROM GameSessions";
        string saved = connection.Scalar<string>(durableFields);
        using HttpResponseMessage rejected = await Post(client, GamePath(initial, "/move"), new MoveRequest(Direction.Up, 0));
        await AssertProblem(rejected, HttpStatusCode.BadRequest, "invalid-request");
        Assert.Equal(saved, connection.Scalar<string>(durableFields));

        connection.Execute("""
            CREATE TRIGGER fail_update BEFORE UPDATE OF Revision ON GameSessions
            BEGIN SELECT RAISE(ABORT, 'test database failure detail'); END
            """);
        using HttpResponseMessage failed = await Post(client, GamePath(initial, "/move"), new MoveRequest(Direction.Right, 0));
        await AssertProblem(failed, HttpStatusCode.ServiceUnavailable, "persistence-unavailable");
        Assert.DoesNotContain("test database failure detail", await failed.Content.ReadAsStringAsync());
        Assert.Equal(saved, connection.Scalar<string>(durableFields));

        connection.Execute("DROP TRIGGER fail_update");
        GameSnapshot unchanged = await Read(client, initial);
        Assert.Equal(initial.Player, unchanged.Player);
        Assert.Equal(initial.Guards, unchanged.Guards);
        Assert.Equal(0, unchanged.Revision);
        GameSnapshot advanced = await Move(client, unchanged, Direction.Right);
        Assert.Equal(1, advanced.TurnCount);
        Assert.Equal(1, connection.Scalar<long>("SELECT Revision FROM GameSessions"));
    }

    [Fact]
    public async Task EscapeAndScoreCommitTogetherAndOnlyOnce()
    {
        await using var storage = new SqliteTestHost();
        GameSnapshot escaped;
        using (var host = new SqliteTestHost(storage.ConnectionString))
        using (HttpClient client = host.CreateClient())
        using (SqliteConnection connection = Open(storage))
        {
            GameSnapshot nearGate = await Play(client, await Create(client, Easy), EscapeRoute[..^1]);
            Assert.Equal(GameStatus.Playing, nearGate.Status);
            connection.Execute("""
                CREATE TRIGGER fail_completion BEFORE INSERT ON CompletedRuns
                BEGIN SELECT RAISE(ABORT, 'test completion obstruction'); END
                """);
            using HttpResponseMessage failed = await Post(client, GamePath(nearGate, "/move"),
                new MoveRequest(DirectionFor(EscapeRoute[^1]), nearGate.Revision));
            await AssertProblem(failed, HttpStatusCode.ServiceUnavailable, "persistence-unavailable");
            Assert.Equal(nearGate.Revision, connection.Scalar<long>("SELECT Revision FROM GameSessions"));
            Assert.Equal(0, connection.Scalar<long>("SELECT count(*) FROM CompletedRuns"));
            Assert.Equal(GameStatus.Playing, (await Read(client, nearGate)).Status);
            Assert.Empty(await Leaderboard(client));
            connection.Execute("DROP TRIGGER fail_completion");

            var attempted = new
            {
                direction = "left",
                expectedRevision = nearGate.Revision,
                finalScore = 999999999,
                turnCount = 0,
                captureCount = 0,
                remainingLives = 99999,
                ranked = false
            };
            HttpResponseMessage[] requests = await Task.WhenAll(Enumerable.Range(0, 4)
                .Select(_ => Post(client, GamePath(nearGate, "/move"), attempted)));
            try
            {
                escaped = await ReadSnapshot(Assert.Single(requests, response => response.StatusCode == HttpStatusCode.OK));
                foreach (HttpResponseMessage response in requests.Where(response => response.StatusCode != HttpStatusCode.OK))
                {
                    await AssertProblem(response, HttpStatusCode.Conflict, "stale-revision");
                }
            }
            finally
            {
                foreach (HttpResponseMessage response in requests)
                {
                    response.Dispose();
                }
            }

            Assert.Equal(GameStatus.MazeCompleted, escaped.Status);
            Assert.Equal(nearGate.RunId, escaped.RunId);
            Assert.Equal(22, escaped.TurnCount);
            long calculated = 1000 + 100 * escaped.CollectedKeys + 200 * escaped.Player.Lives - 5 * escaped.TurnCount;
            Assert.Equal(calculated, escaped.FinalScore);
            Assert.Equal(1, connection.Scalar<long>("SELECT count(*) FROM CompletedRuns"));
            Assert.Equal(escaped.FinalScore, connection.Scalar<long>("SELECT Score FROM CompletedRuns"));
            Assert.Equal(escaped.Revision, connection.Scalar<long>("SELECT Revision FROM GameSessions"));
        }

        using var restartedHost = new SqliteTestHost(storage.ConnectionString);
        using HttpClient restarted = restartedHost.CreateClient();
        GameSnapshot restored = await Read(restarted, escaped);
        Assert.Equal(escaped.FinalScore, restored.FinalScore);
        CompletedRunSummary recorded = Assert.Single(await History(restarted, restored));
        Assert.Equal(escaped.RunId, recorded.RunId);
        Assert.Equal(escaped.FinalScore, recorded.Score);
        Assert.True(recorded.Ranked);
        LeaderboardEntry leader = Assert.Single(await Leaderboard(restarted, "?seed=-317&difficulty=easy"));
        Assert.Equal(recorded.Score, leader.Score);
        Assert.Equal(1, leader.Rank);

        GameSnapshot other = await Create(restarted, Easy, "Another");
        Assert.Empty(await History(restarted, other));
        using HttpResponseMessage next = await Post(restarted, GamePath(restored, "/next-dungeon"),
            new NextDungeonRequest(restored.Revision, Cellar));
        GameSnapshot progressed = await ReadSnapshot(next);
        Assert.NotEqual(recorded.RunId, progressed.RunId);
        Assert.Null(progressed.FinalScore);
        Assert.Equal(0, progressed.TurnCount);
        Assert.Equal(recorded, Assert.Single(await History(restarted, progressed)));

        using var nextHost = new SqliteTestHost(storage.ConnectionString);
        using HttpClient afterProgression = nextHost.CreateClient();
        Assert.Equal(progressed.RunId, (await Read(afterProgression, progressed)).RunId);
        using HttpResponseMessage deleted = await afterProgression.DeleteAsync(GamePath(progressed,
            $"?expectedRevision={progressed.Revision}"));
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);
        using HttpResponseMessage privateHistory = await afterProgression.GetAsync(GamePath(progressed, "/history"));
        await AssertProblem(privateHistory, HttpStatusCode.NotFound, "game-not-found");
        Assert.Equal(leader, Assert.Single(await Leaderboard(afterProgression)));
    }

    [Fact]
    public async Task RetentionSweepRemovesTheDurableSessionButKeepsItsRankedRun()
    {
        await using var storage = new SqliteTestHost();
        var clock = new RetentionClock();
        using var host = storage.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Sessions:IdleTimeout"] = "00:00:01",
                ["Sessions:DurableRetention"] = "00:00:02",
                ["Sessions:SweepInterval"] = "00:00:01"
            }));
            builder.ConfigureTestServices(services => services.Replace(ServiceDescriptor.Singleton<TimeProvider>(clock)));
        });
        using HttpClient client = host.CreateClient();
        GameSnapshot escaped = await Play(client, await Create(client, Easy), EscapeRoute);
        using SqliteConnection database = Open(storage);
        Assert.Equal(1, database.Scalar<long>("SELECT count(*) FROM GameSessions"));
        clock.Advance(TimeSpan.FromSeconds(3));

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        while (database.Scalar<long>("SELECT count(*) FROM GameSessions") != 0)
        {
            await Task.Delay(50, timeout.Token);
        }

        using HttpResponseMessage expired = await client.GetAsync(GamePath(escaped, "/history"));
        await AssertProblem(expired, HttpStatusCode.NotFound, "game-not-found");
        Assert.Equal(escaped.FinalScore, Assert.Single(await Leaderboard(client)).Score);
    }

    [Fact]
    public async Task LeaderboardFiltersAndTieBreakersAreAppliedInSqlite()
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        Assert.Empty(await Leaderboard(client));
        using SqliteConnection database = Open(host);
        DateTime day = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        InsertRun(database, 1, "Guid first", 600, 10, day, Difficulty.Easy, -317);
        InsertRun(database, 2, "Guid second", 600, 10, day, Difficulty.Easy, -317);
        InsertRun(database, 3, "Later", 600, 10, day.AddDays(1), Difficulty.Easy, 10);
        InsertRun(database, 4, "Slower", 600, 11, day.AddDays(-1), Difficulty.Normal, -317);
        InsertRun(database, 5, "Highest", 700, 23, day, Difficulty.Hard, -317);
        InsertRun(database, 6, "Lower", 500, 2, day, Difficulty.Easy, -317);
        InsertRun(database, 7, "Classic", 900, 1, day, null, -317, DungeonMode.Classic, false);
        InsertRun(database, 8, "Cellar", 999, 8, day, null, null, DungeonMode.Predefined, false);
        InsertRun(database, 9, "Unofficial preset", 9999, 1, day, Difficulty.Easy, -317, ranked: false);

        LeaderboardEntry[] board = await Leaderboard(client);
        Assert.Equal(["Highest", "Guid first", "Guid second", "Later", "Slower", "Lower"], board.Select(run => run.PlayerName));
        Assert.Equal(Enumerable.Range(1, 6), board.Select(run => run.Rank));
        Assert.Equal(["Guid first", "Guid second"], (await Leaderboard(client, "?difficulty=easy&seed=-317&limit=2"))
            .Select(run => run.PlayerName));
        Assert.Equal("Classic", Assert.Single(await Leaderboard(client, "?mode=classic")).PlayerName);
        Assert.Equal("Cellar", Assert.Single(await Leaderboard(client, "?mode=predefined&dungeonId=1")).PlayerName);
        Assert.Empty(await Leaderboard(client, "?seed=311"));

        for (int index = 11; index < 115; index++)
        {
            InsertRun(database, index, "Run " + index, 50, 8, day, Difficulty.Easy, 721);
        }
        Assert.Equal(20, (await Leaderboard(client, "?seed=721")).Length);
        Assert.Equal(100, (await Leaderboard(client, "?seed=721&limit=100")).Length);
        using HttpResponseMessage response = await client.GetAsync("/api/leaderboard");
        using JsonDocument raw = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        foreach (JsonElement entry in raw.RootElement.EnumerateArray())
        {
            Assert.False(entry.TryGetProperty("gameId", out _));
            Assert.False(entry.TryGetProperty("sessionId", out _));
            Assert.False(entry.TryGetProperty("tokenHash", out _));
        }
    }

    [Theory]
    [InlineData("?limit=0")]
    [InlineData("?limit=101")]
    [InlineData("?limit=not-a-number")]
    [InlineData("?difficulty=1")]
    [InlineData("?difficulty=expert")]
    [InlineData("?seed=2147483648")]
    [InlineData("?mode=other")]
    [InlineData("?dungeonId=3")]
    public async Task InvalidLeaderboardFiltersUseProblemDetails(string query)
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        using HttpResponseMessage response = await client.GetAsync("/api/leaderboard" + query);
        await AssertProblem(response, HttpStatusCode.BadRequest, "invalid-request");
    }

    [Fact]
    public async Task ACompletedClassicRunIsHistoricalButNotRanked()
    {
        await using var host = new SqliteTestHost();
        using HttpClient client = host.CreateClient();
        var setup = new DungeonSelection(DungeonMode.Classic, Seed: 1, Rows: 9, Columns: 9);
        GameSnapshot state = await Create(client, setup);
        Maze maze = new DungeonGenerator().Generate(9, 9, 1);
        Coordinate[] path = new PathFinder().FindPath(maze, maze.Exit, maze.Entrance).Reverse().ToArray();
        for (int index = 1; index < path.Length; index++)
        {
            Direction direction = (path[index].Row - path[index - 1].Row, path[index].Column - path[index - 1].Column) switch
            {
                (1, 0) => Direction.Down,
                (-1, 0) => Direction.Up,
                (0, 1) => Direction.Right,
                _ => Direction.Left
            };
            state = await Move(client, state, direction);
        }

        Assert.Equal(GameStatus.MazeCompleted, state.Status);
        Assert.False(Assert.Single(await History(client, state)).Ranked);
        Assert.Empty(await Leaderboard(client));
        Assert.Equal(state.FinalScore, Assert.Single(await Leaderboard(client, "?mode=classic")).Score);
    }

    private sealed class RetentionClock : TimeProvider
    {
        private long elapsedTicks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch.AddTicks(Interlocked.Read(ref elapsedTicks));
        internal void Advance(TimeSpan amount) => Interlocked.Add(ref elapsedTicks, amount.Ticks);
    }

    private static void InsertRun(SqliteConnection database, int id, string name, int score, int turns, DateTime completed,
        Difficulty? difficulty, int? seed, DungeonMode mode = DungeonMode.Procedural, bool ranked = true)
    {
        database.Execute("""
            INSERT INTO CompletedRuns (RunId, SessionId, PlayerName, DungeonName, DungeonId, Mode, Difficulty, Seed,
                GenerationConfiguration, ScoringVersion, Pathfinding, CollectedKeys, RequiredKeys, TurnCount, CaptureCount,
                RemainingLives, Score, Ranked, CompletedUtc)
            VALUES ($id, $session, $name, 'Dungeon', $dungeonId, $mode, $difficulty, $seed,
                '{}', 1, 0, 4, 4, $turns, 0, 3, $score, $ranked, $completed)
            """, ("$id", new Guid(id, 0, 0, new byte[8])), ("$session", Guid.NewGuid()), ("$name", name),
            ("$dungeonId", mode == DungeonMode.Predefined ? 1 : null), ("$mode", (int)mode),
            ("$difficulty", (int?)difficulty), ("$seed", seed), ("$turns", turns), ("$score", score),
            ("$ranked", ranked), ("$completed", completed));
    }
}
