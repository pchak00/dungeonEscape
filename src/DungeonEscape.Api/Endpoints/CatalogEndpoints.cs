using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Services;
using DungeonEscape.Core.Generation;

namespace DungeonEscape.Api.Endpoints;

internal static class CatalogEndpoints
{
    internal static void MapCatalog(this IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dungeons", (GameEngineFactory factory) => TypedResults.Ok(factory.GetCatalog()))
            .WithName("GetDungeons").WithTags("Dungeon catalog");
        app.MapGet("/api/difficulties", () => TypedResults.Ok(Enum.GetValues<Difficulty>().Select(ToPreset).ToArray()))
            .WithName("GetDifficulties").WithTags("Dungeon catalog");
    }

    private static DifficultyPreset ToPreset(Difficulty difficulty)
    {
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(difficulty);
        return new DifficultyPreset(difficulty, configuration.Rows, configuration.Columns, configuration.EnemyCount,
            configuration.HunterCount, configuration.SentinelCount, configuration.WraithCount, configuration.SentinelDetectionRadius,
            configuration.StartingLives, configuration.KeyCount, configuration.RequiredKeyPercentage, configuration.RequiredKeys,
            configuration.PowerUpCount, configuration.ExtraPassagePercentage);
    }
}
