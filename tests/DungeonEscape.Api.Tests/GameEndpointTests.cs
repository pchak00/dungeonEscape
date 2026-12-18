using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using Microsoft.AspNetCore.Mvc.Testing;
using static DungeonEscape.Api.Tests.ApiTestSupport;

namespace DungeonEscape.Api.Tests;

public sealed class GameEndpointTests(WebApplicationFactory<Program> host) : IClassFixture<WebApplicationFactory<Program>>
{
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

    private static int Count(GameSnapshot state, StoredPowerUpType type) =>
        Assert.Single(state.Inventory, item => item.Type == type).Count;

    private static async Task<GameSnapshot> WalkTo(HttpClient client, GameSnapshot state, Cell target)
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
