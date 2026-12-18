using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;

namespace DungeonEscape.Api.Persistence;

internal sealed class CompletedRunRow
{
    public Guid RunId { get; init; }
    // Historical grouping survives deletion of the session and its private snapshot.
    public Guid SessionId { get; init; }
    public required string PlayerName { get; init; }
    public required string DungeonName { get; init; }
    public int? DungeonId { get; init; }
    public DungeonMode Mode { get; init; }
    public Difficulty? Difficulty { get; init; }
    public int? Seed { get; init; }
    public required string GenerationConfiguration { get; init; }
    public int ScoringVersion { get; init; }
    public PathfindingAlgorithm Pathfinding { get; init; }
    public int CollectedKeys { get; init; }
    public int RequiredKeys { get; init; }
    public long TurnCount { get; init; }
    public int CaptureCount { get; init; }
    public int RemainingLives { get; init; }
    public long Score { get; init; }
    public bool Ranked { get; init; }
    public DateTime CompletedUtc { get; init; }
}
