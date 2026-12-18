using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using Microsoft.AspNetCore.Mvc;

namespace DungeonEscape.Api.Tests;

internal static class ApiTestSupport
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) }
    };

    internal static readonly DungeonSelection Cellar = new(DungeonMode.Predefined, DungeonId: 1);
    internal static readonly DungeonSelection Easy = new(DungeonMode.Procedural, Difficulty: Difficulty.Easy, Seed: -317);

    internal static async Task<GameSnapshot> Create(HttpClient client, DungeonSelection? dungeon = null,
        string name = "Explorer", PathfindingAlgorithm? algorithm = null)
    {
        using HttpResponseMessage response = await Post(client, "/api/games", new CreateGameRequest(name, dungeon ?? Cellar, algorithm));
        GameSnapshot state = await ReadSnapshot(response, HttpStatusCode.Created);
        Assert.Equal(GamePath(state), response.Headers.Location?.OriginalString);
        return state;
    }

    internal static async Task<GameSnapshot> Read(HttpClient client, GameSnapshot state)
    {
        using HttpResponseMessage response = await client.GetAsync(GamePath(state));
        Assert.True(response.Headers.CacheControl?.NoStore);
        return await ReadSnapshot(response);
    }

    internal static async Task<GameSnapshot> Move(HttpClient client, GameSnapshot state, Direction direction)
    {
        using HttpResponseMessage response = await Post(client, GamePath(state, "/move"), new MoveRequest(direction, state.Revision));
        return await ReadSnapshot(response);
    }

    internal static Direction DirectionFor(char move) => move switch
    {
        'w' => Direction.Up,
        'a' => Direction.Left,
        's' => Direction.Down,
        'd' => Direction.Right,
        _ => throw new ArgumentOutOfRangeException(nameof(move))
    };

    internal static async Task<GameSnapshot> Play(HttpClient client, GameSnapshot state, string route)
    {
        foreach (char step in route)
        {
            state = await Move(client, state, DirectionFor(step));
        }

        return state;
    }

    internal static async Task<CompletedRunSummary[]> History(HttpClient client, GameSnapshot state, string query = "") =>
        Assert.IsType<CompletedRunSummary[]>(await client.GetFromJsonAsync<CompletedRunSummary[]>(GamePath(state, "/history") + query, Json));

    internal static async Task<LeaderboardEntry[]> Leaderboard(HttpClient client, string query = "") =>
        Assert.IsType<LeaderboardEntry[]>(await client.GetFromJsonAsync<LeaderboardEntry[]>("/api/leaderboard" + query, Json));

    internal static Task<HttpResponseMessage> Post<T>(HttpClient client, string path, T body) =>
        client.PostAsJsonAsync(path, body, Json);

    internal static async Task<GameSnapshot> ReadSnapshot(HttpResponseMessage response, HttpStatusCode expected = HttpStatusCode.OK)
    {
        Assert.True(response.StatusCode == expected, $"Expected {expected}, got {response.StatusCode}. {await response.Content.ReadAsStringAsync()}");
        return Assert.IsType<GameSnapshot>(await response.Content.ReadFromJsonAsync<GameSnapshot>(Json));
    }

    internal static async Task AssertProblem(HttpResponseMessage response, HttpStatusCode status, string? code = null)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
        ProblemDetails problem = Assert.IsType<ProblemDetails>(await response.Content.ReadFromJsonAsync<ProblemDetails>());
        Assert.Equal((int)status, problem.Status);
        Assert.False(string.IsNullOrWhiteSpace(problem.Title));
        if (code is not null)
        {
            Assert.Equal(code, Assert.IsType<JsonElement>(problem.Extensions["code"]).GetString());
        }
    }

    internal static string GamePath(GameSnapshot state, string suffix = "") => $"/api/games/{state.GameId}{suffix}";
}
