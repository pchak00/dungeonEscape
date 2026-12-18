using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;

namespace DungeonEscape.Api.Persistence;

internal sealed class GameSessionRow
{
    public Guid Id { get; init; }
    public required string TokenHash { get; init; }
    public string Snapshot { get; set; } = "";
    public int SnapshotVersion { get; set; }
    public long Revision { get; set; }
    public GameStatus Status { get; set; }
    public DateTime CreatedUtc { get; init; }
    public DateTime LastAccessedUtc { get; set; }
    public DateTime LastUpdatedUtc { get; set; }
    public Guid CurrentRunId { get; set; }
    public DungeonMode Mode { get; set; }
    public Difficulty? Difficulty { get; set; }
    public PathfindingAlgorithm Pathfinding { get; init; }
    public long TurnCount { get; set; }
    public int CaptureCount { get; set; }
    public long? FinalScore { get; set; }
    public string EventsJson { get; set; } = "[]";
}
