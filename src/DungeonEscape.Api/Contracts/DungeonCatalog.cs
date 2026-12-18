using DungeonEscape.Core.Generation;

namespace DungeonEscape.Api.Contracts;

public sealed record PredefinedDungeon(int Id, string Name, int Rows, int Columns);
public sealed record ClassicDimensions(int Minimum, int Maximum);
public sealed record DungeonCatalog(IReadOnlyList<PredefinedDungeon> Predefined, IReadOnlyList<DungeonMode> Modes,
    ClassicDimensions ClassicDimensions, IReadOnlyList<PathfindingAlgorithm> PathfindingAlgorithms);

public sealed record DifficultyPreset(Difficulty Id, int Rows, int Columns, int EnemyCount, int HunterCount,
    int SentinelCount, int WraithCount, int SentinelDetectionRadius, int StartingLives, int TotalKeys,
    int RequiredKeyPercentage, int RequiredKeys, int PowerUpCount, int ExtraPassagePercentage);
