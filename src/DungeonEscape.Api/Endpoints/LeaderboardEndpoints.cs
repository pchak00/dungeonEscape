using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Services;
using DungeonEscape.Core.Generation;

namespace DungeonEscape.Api.Endpoints;

internal static class LeaderboardEndpoints
{
    internal static void MapLeaderboard(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/leaderboard", async (string? difficulty, int? seed, int? dungeonId, string? mode, int? limit,
            CompletedRuns runs, CancellationToken cancellationToken) =>
        {
            Difficulty? selectedDifficulty = NamedValue<Difficulty>(difficulty);
            DungeonMode? selectedMode = mode is null ? DungeonMode.Procedural : NamedValue<DungeonMode>(mode);
            if ((difficulty is not null && selectedDifficulty is null) || selectedMode is null
                || limit is <= 0 or > CompletedRuns.MaximumLimit || dungeonId is not (null or 1 or 2))
            {
                return GameEndpoints.ToResult(GameOperation.Invalid(
                    "Use a known difficulty or mode, dungeon ID 1 or 2, and a limit from 1 through 100."));
            }

            return Results.Ok(await runs.LeaderboardAsync(selectedMode.Value, selectedDifficulty, seed,
                dungeonId, limit ?? CompletedRuns.DefaultLimit, cancellationToken));
        }).WithName("GetLeaderboard").WithTags("Completed runs").Produces<LeaderboardEntry[]>()
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static T? NamedValue<T>(string? value) where T : struct, Enum =>
        Enum.GetNames<T>().Contains(value, StringComparer.OrdinalIgnoreCase) ? Enum.Parse<T>(value!, ignoreCase: true) : null;
}
