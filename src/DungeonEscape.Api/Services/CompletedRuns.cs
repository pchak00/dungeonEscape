using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Core.Generation;
using Microsoft.EntityFrameworkCore;

namespace DungeonEscape.Api.Services;

internal sealed class CompletedRuns
{
    internal const int DefaultLimit = 20;
    internal const int MaximumLimit = 100;
    internal const int MaximumOffset = 10_000;

    internal static CompletedRunSummary Summarize(CompletedRunRow run) =>
        new(run.RunId, run.PlayerName, run.DungeonName, run.DungeonId, run.Mode, run.Difficulty, run.Seed,
            run.ScoringVersion, run.Pathfinding, run.CollectedKeys, run.RequiredKeys, run.TurnCount, run.CaptureCount,
            run.RemainingLives, run.Score, run.Ranked, AsUtc(run.CompletedUtc));

    private static DateTimeOffset AsUtc(DateTime timestamp) => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
