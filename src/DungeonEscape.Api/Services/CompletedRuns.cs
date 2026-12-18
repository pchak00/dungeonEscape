using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Core.Generation;
using Microsoft.EntityFrameworkCore;

namespace DungeonEscape.Api.Services;

internal sealed class CompletedRuns(IDbContextFactory<GameDbContext> databases)
{
    internal const int DefaultLimit = 20;
    internal const int MaximumLimit = 100;
    internal const int MaximumOffset = 10_000;

    internal async Task<LeaderboardEntry[]> LeaderboardAsync(DungeonMode mode, Difficulty? difficulty, int? seed,
        int? dungeonId, int limit, CancellationToken cancellationToken)
    {
        await using GameDbContext database = await databases.CreateDbContextAsync(cancellationToken);
        IQueryable<CompletedRunRow> query = database.CompletedRuns.AsNoTracking().Where(run => run.Mode == mode);
        if (mode == DungeonMode.Procedural)
        {
            query = query.Where(run => run.Ranked);
        }
        if (difficulty.HasValue)
        {
            query = query.Where(run => run.Difficulty == difficulty);
        }
        if (seed.HasValue)
        {
            query = query.Where(run => run.Seed == seed);
        }
        if (dungeonId.HasValue)
        {
            query = query.Where(run => run.DungeonId == dungeonId);
        }

        List<CompletedRunRow> runs = await query.OrderByDescending(run => run.Score).ThenBy(run => run.TurnCount)
            .ThenBy(run => run.CompletedUtc).ThenBy(run => run.RunId).Take(limit).ToListAsync(cancellationToken);

        return runs.Select((run, index) => new LeaderboardEntry(index + 1, run.PlayerName, run.Score, run.Difficulty,
            run.DungeonName, run.DungeonId, run.Mode, run.Seed, run.TurnCount, run.CaptureCount, run.RemainingLives,
            AsUtc(run.CompletedUtc))).ToArray();
    }

    internal static CompletedRunSummary Summarize(CompletedRunRow run) =>
        new(run.RunId, run.PlayerName, run.DungeonName, run.DungeonId, run.Mode, run.Difficulty, run.Seed,
            run.ScoringVersion, run.Pathfinding, run.CollectedKeys, run.RequiredKeys, run.TurnCount, run.CaptureCount,
            run.RemainingLives, run.Score, run.Ranked, AsUtc(run.CompletedUtc));

    private static DateTimeOffset AsUtc(DateTime timestamp) => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);
}
