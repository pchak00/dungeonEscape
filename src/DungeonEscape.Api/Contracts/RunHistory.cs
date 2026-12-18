using DungeonEscape.Core.Generation;

namespace DungeonEscape.Api.Contracts;

public sealed record CompletedRunSummary(Guid RunId, string PlayerName, string DungeonName, int? DungeonId,
    DungeonMode Mode, Difficulty? Difficulty, int? Seed, int ScoringVersion, PathfindingAlgorithm Pathfinding,
    int CollectedKeys, int RequiredKeys, long Turns, int Captures, int RemainingLives, long Score, bool Ranked,
    DateTimeOffset CompletedAt);

public sealed record LeaderboardEntry(int Rank, string PlayerName, long Score, Difficulty? Difficulty,
    string DungeonName, int? DungeonId, DungeonMode Mode, int? Seed, long Turns, int Captures,
    int RemainingLives, DateTimeOffset CompletedAt);
