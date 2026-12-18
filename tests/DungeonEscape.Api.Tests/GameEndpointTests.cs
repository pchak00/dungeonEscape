using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using static DungeonEscape.Api.Tests.ApiTestSupport;

namespace DungeonEscape.Api.Tests;

public sealed class GameEndpointTests : IAsyncLifetime
{
    private readonly SqliteTestHost host = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => host.DisposeAsync().AsTask();

    [Fact]
    public async Task HealthCatalogAndOpenApiDescribeTheApplication()
    {
        using HttpClient client = host.CreateClient();
        JsonElement health = await client.GetFromJsonAsync<JsonElement>("/health");
        Assert.Equal("ok", health.GetProperty("status").GetString());
        DungeonCatalog catalog = Assert.IsType<DungeonCatalog>(
            await client.GetFromJsonAsync<DungeonCatalog>("/api/dungeons", Json));
        Assert.Equal(["The Cellar", "The Catacombs"], catalog.Predefined.Select(dungeon => dungeon.Name));
        Assert.Equal(Enum.GetValues<DungeonMode>(), catalog.Modes);
        Assert.Equal(new ClassicDimensions(9, 49), catalog.ClassicDimensions);
        Assert.Equal(Enum.GetValues<PathfindingAlgorithm>(), catalog.PathfindingAlgorithms);

        DifficultyPreset[] presets = Assert.IsType<DifficultyPreset[]>(
            await client.GetFromJsonAsync<DifficultyPreset[]>("/api/difficulties", Json));
        Assert.Equal([Difficulty.Easy, Difficulty.Normal, Difficulty.Hard], presets.Select(item => item.Id));
        Assert.Equal(6, presets[1].RequiredKeys);

        JsonElement api = await client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        JsonElement paths = api.GetProperty("paths");
        Assert.True(paths.GetProperty("/api/games").GetProperty("post").GetProperty("responses").TryGetProperty("201", out _));
        Assert.True(paths.GetProperty("/api/games/{gameId}/move").GetProperty("post").GetProperty("responses")
            .TryGetProperty("409", out _));
    }

    [Theory]
    [InlineData("""{"playerName":"","dungeon":{"mode":"predefined","dungeonId":1}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"predefined","dungeonId":20}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"predefined","dungeonId":1,"seed":1}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"procedural"}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"procedural","difficulty":1}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"procedural","difficulty":"easy","seed":2147483648}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"classic","rows":50,"columns":9}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"classic","rows":9,"columns":-1}}""")]
    [InlineData("""{"playerName":"Explorer","dungeon":{"mode":"predefined","dungeonId":1},"pathfinding":"other"}""")]
    [InlineData("{ broken json")]
    [InlineData("null")]
    public async Task InvalidCreationReturnsProblemDetails(string json)
    {
        using HttpClient client = host.CreateClient();
        using var body = new StringContent(json, Encoding.UTF8, "application/json");
        using HttpResponseMessage result = await client.PostAsync("/api/games", body);
        await AssertProblem(result, HttpStatusCode.BadRequest, "invalid-request");
    }

    [Fact]
    public async Task PredefinedMovementAndGuardPositionsMatchTheCoreEngine()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot initial = await Create(client);
        Assert.Equal("The Cellar", initial.DungeonName);
        Assert.Equal(DungeonMode.Predefined, initial.Mode);
        Assert.Null(initial.Seed);
        Assert.Null(initial.Difficulty);
        Assert.Equal(new Cell(0, 0), initial.Player.Position);
        Assert.Equal((6, 8), (initial.Rows, initial.Columns));
        Assert.Equal(2, initial.RequiredKeys);
        Assert.All(initial.Guards, guard => Assert.Equal(EnemyType.Hunter, guard.Type));
        GroundPowerUp keyMagnet = Assert.Single(initial.GroundPowerUps, powerUp => powerUp.Type == "KeyMagnet");
        Assert.True(keyMagnet.ActivatesImmediately);

        var engine = new GameEngine(new Player("Explorer", default, new Inventory()));
        engine.StartMaze(1);
        TurnResult result = engine.MovePlayer(Direction.Right);
        GameSnapshot updated = await Move(client, initial, Direction.Right);
        Assert.Equal(new Cell(engine.Player.Location.Row, engine.Player.Location.Column), updated.Player.Position);
        Assert.Equal(engine.ActiveMaze.Guards.Select(guard => new Cell(guard.Location.Row, guard.Location.Column)),
            updated.Guards.Select(guard => guard.Position));
        Assert.Equal(result.Events.Select(gameEvent => gameEvent.Type), updated.Events.Select(gameEvent => gameEvent.Type));
    }

    [Fact]
    public async Task ClassicDimensionsAndProceduralDefaultsAreAvailable()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot classic = await Create(client, new DungeonSelection(DungeonMode.Classic, Seed: 239, Rows: 10, Columns: 18));
        Assert.Equal((10, 18), (classic.Rows, classic.Columns));
        Assert.Equal(239, classic.Seed);
        Assert.Equal(2, classic.RequiredKeys);
        Assert.All(classic.Guards, guard => Assert.Equal(EnemyType.Hunter, guard.Type));

        GameSnapshot normal = await Create(client, new DungeonSelection(DungeonMode.Procedural, Difficulty: Difficulty.Normal));
        Assert.NotNull(normal.Seed);
        Assert.Equal(6, normal.RequiredKeys);
        Assert.Equal([EnemyType.Hunter, EnemyType.Sentinel, EnemyType.Wraith], normal.Guards.Select(guard => guard.Type));
    }

    [Fact]
    public async Task RejectedMovesAndPowerUpsDoNotAdvanceTurnsOrRevisions()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot state = await Create(client);
        using HttpResponseMessage invalidMove = await Post(client, GamePath(state, "/move"), new MoveRequest(Direction.Up, 0));
        await AssertProblem(invalidMove, HttpStatusCode.BadRequest, "invalid-request");
        using HttpResponseMessage missingRevision = await Post(client, GamePath(state, "/move"), new { direction = "right" });
        await AssertProblem(missingRevision, HttpStatusCode.BadRequest, "invalid-request");
        using HttpResponseMessage unavailable = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.StunGuard, 0, GuardId: 1));
        await AssertProblem(unavailable, HttpStatusCode.Conflict, "power-up-unavailable");
        using HttpResponseMessage invalidTarget = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.RemoveWall, 0, Target: new Cell(-1, 0)));
        await AssertProblem(invalidTarget, HttpStatusCode.BadRequest, "invalid-request");

        GameSnapshot current = await Read(client, state);
        Assert.Equal(0, current.TurnCount);
        Assert.Equal(0, current.Revision);
        Assert.Equal(state.Guards, current.Guards);
        Assert.Equal(state.Player, current.Player);
        Assert.Empty(current.Events);
    }

    [Fact]
    public async Task PlayerCollectsGroundPowerUpsAndCanStunOrRemoveAWall()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot state = await Create(client, Easy);
        GroundPowerUp stun = state.GroundPowerUps.First(powerUp => powerUp.Type == "StunGuard");
        GroundPowerUp breaker = state.GroundPowerUps.First(powerUp => powerUp.Type == "RemoveWall");
        state = await WalkTo(client, state, stun.Position);
        Assert.DoesNotContain(state.GroundPowerUps, powerUp => powerUp.Position == stun.Position);
        Assert.Contains(state.Events, item => item == new GameplayEvent(GameEventType.PowerUpCollected, "StunGuard"));

        using HttpResponseMessage invalidGuard = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.StunGuard, state.Revision, GuardId: 999));
        await AssertProblem(invalidGuard, HttpStatusCode.BadRequest, "invalid-request");
        Assert.Equal(state.Revision, (await Read(client, state)).Revision);

        GuardSnapshot targetGuard = Assert.Single(state.Guards);
        using HttpResponseMessage stunned = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.StunGuard, state.Revision, GuardId: targetGuard.Id));
        GameSnapshot afterStun = await ReadSnapshot(stunned);
        Assert.Equal(state.Revision + 1, afterStun.Revision);
        Assert.Equal(state.TurnCount + 1, afterStun.TurnCount);
        GuardSnapshot paused = Assert.Single(afterStun.Guards);
        Assert.Equal(targetGuard.Position, paused.Position);
        Assert.Equal(4, paused.StunTurnsRemaining);
        Assert.Equal(0, Count(afterStun, StoredPowerUpType.StunGuard));

        state = await WalkTo(client, afterStun, breaker.Position);
        using HttpResponseMessage invalidWall = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.RemoveWall, state.Revision, Target: state.Entrance));
        await AssertProblem(invalidWall, HttpStatusCode.BadRequest, "invalid-request");

        Cell wall = state.Walls[0];
        using HttpResponseMessage removed = await Post(client, GamePath(state, "/powerups"),
            new PowerUpRequest(StoredPowerUpType.RemoveWall, state.Revision, Target: wall));
        GameSnapshot afterRemoval = await ReadSnapshot(removed);
        Assert.Equal(state.Revision + 1, afterRemoval.Revision);
        Assert.DoesNotContain(wall, afterRemoval.Walls);
        Assert.Equal(0, Count(afterRemoval, StoredPowerUpType.RemoveWall));

        using HttpResponseMessage restarted = await Post(client, GamePath(state, "/restart"), new RestartRequest(afterRemoval.Revision));
        GameSnapshot fresh = await ReadSnapshot(restarted);
        Assert.Equal(afterRemoval.Revision + 1, fresh.Revision);
        Assert.Equal(state.Seed, fresh.Seed);
        Assert.Equal(0, fresh.TurnCount);
        Assert.Equal(5, fresh.Player.Lives);
        Assert.Equal(fresh.Entrance, fresh.Player.Position);
        Assert.Contains(wall, fresh.Walls);
        Assert.Contains(stun, fresh.GroundPowerUps);
        Assert.Equal(new GameplayEvent(GameEventType.MazeRestarted, "manual"), Assert.Single(fresh.Events));
    }

    [Fact]
    public async Task CaptureConsumesLivesAndLastLifeRestoresTheDungeon()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot initial = await Create(client);
        GameSnapshot current = initial;
        for (int capture = 1; capture <= 3; capture++)
        {
            for (int steps = 0; steps < 3; steps++)
            {
                current = await Move(client, current, Direction.Down);
                if (current.Events.Any(item => item.Type == GameEventType.PlayerCaptured))
                {
                    break;
                }
            }

            Assert.Contains(current.Events, item => item.Type == GameEventType.PlayerCaptured);
            Assert.Equal(initial.Entrance, current.Player.Position);
            Assert.Equal(initial.Guards, current.Guards);
            Assert.Equal(capture < 3 ? 3 - capture : 3, current.Player.Lives);
            Assert.Equal(capture == 3, current.Events.Any(item => item.Type == GameEventType.MazeRestarted));
            Assert.Equal(capture < 3 ? capture : 0, current.CaptureCount);
            if (capture < 3)
            {
                Assert.Equal(initial.RunId, current.RunId);
                Assert.Equal(current.Revision, current.TurnCount);
            }
        }

        Assert.True(current.Revision > 0);
        Assert.Equal(0, current.TurnCount);
        Assert.NotEqual(initial.RunId, current.RunId);
        Assert.Null(current.FinalScore);
        Assert.Equal(initial.RemainingKeys, current.RemainingKeys);
    }

    [Fact]
    public async Task KeyCollectionEscapeAndProgressionUseCoreRules()
    {
        using HttpClient client = host.CreateClient();
        GameSnapshot state = await Create(client);
        var nextDungeon = new DungeonSelection(DungeonMode.Predefined, DungeonId: 2);
        using HttpResponseMessage tooSoon = await Post(client, GamePath(state, "/next-dungeon"), new NextDungeonRequest(0, nextDungeon));
        await AssertProblem(tooSoon, HttpStatusCode.Conflict, "dungeon-in-progress");

        foreach (char move in "swdddddddsssss")
        {
            Direction direction = move switch { 's' => Direction.Down, 'w' => Direction.Up, _ => Direction.Right };
            state = await Move(client, state, direction);
        }

        Assert.Equal(GameStatus.MazeCompleted, state.Status);
        Assert.Equal(2, state.CollectedKeys);
        Assert.True(state.ExitOpen);
        Assert.Equal(state.TotalKeys - 2, state.RemainingKeys.Count);
        Assert.Contains(state.Events, item => item.Type == GameEventType.MazeCompleted);
        using HttpResponseMessage finished = await Post(client, GamePath(state, "/move"), new MoveRequest(Direction.Left, state.Revision));
        await AssertProblem(finished, HttpStatusCode.Conflict, "dungeon-completed");

        using HttpResponseMessage next = await Post(client, GamePath(state, "/next-dungeon"),
            new NextDungeonRequest(state.Revision, nextDungeon));
        GameSnapshot progressed = await ReadSnapshot(next);
        Assert.Equal("The Catacombs", progressed.DungeonName);
        Assert.Equal(GameStatus.Playing, progressed.Status);
        Assert.Equal(state.Player.Lives, progressed.Player.Lives);
        Assert.Equal(state.Inventory, progressed.Inventory);
        Assert.Equal(0, progressed.TurnCount);
        Assert.Equal(state.Revision + 1, progressed.Revision);
    }

    private static int Count(GameSnapshot state, StoredPowerUpType type) =>
        Assert.Single(state.Inventory, item => item.Type == type).Count;

    internal static async Task<GameSnapshot> WalkTo(HttpClient client, GameSnapshot state, Cell target)
    {
        // Pick a short route from the public terrain snapshot, then use real HTTP turns for every step.
        var walls = state.Walls.ToHashSet();
        var visited = new HashSet<Cell> { state.Player.Position };
        var frontier = new Queue<(Cell Cell, Direction[] Route)>();
        frontier.Enqueue((state.Player.Position, []));
        while (frontier.TryDequeue(out var entry))
        {
            if (entry.Cell == target)
            {
                foreach (Direction move in entry.Route)
                {
                    state = await Move(client, state, move);
                    Assert.DoesNotContain(state.Events, item => item.Type == GameEventType.PlayerCaptured);
                }
                return state;
            }

            Cell cell = entry.Cell;
            (Cell Cell, Direction Direction)[] neighbors =
            [
                (new Cell(cell.Row - 1, cell.Column), Direction.Up),
                (new Cell(cell.Row + 1, cell.Column), Direction.Down),
                (new Cell(cell.Row, cell.Column - 1), Direction.Left),
                (new Cell(cell.Row, cell.Column + 1), Direction.Right)
            ];

            foreach ((Cell candidate, Direction direction) in neighbors)
            {
                if (candidate.Row >= 0 && candidate.Row < state.Rows && candidate.Column >= 0
                    && candidate.Column < state.Columns && !walls.Contains(candidate) && visited.Add(candidate))
                {
                    frontier.Enqueue((candidate, [.. entry.Route, direction]));
                }
            }
        }

        throw new InvalidOperationException("The test target is unreachable.");
    }
}
