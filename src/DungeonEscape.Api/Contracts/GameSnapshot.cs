using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Contracts;

public sealed record Cell(int Row, int Column);
public sealed record PlayerSnapshot(string Name, Cell Position, int Lives);
public sealed record KeySnapshot(string Name, Cell Position);
public sealed record GuardSnapshot(int Id, EnemyType Type, Cell Position, int StunTurnsRemaining, SentinelMode? Mode);
public sealed record GroundPowerUp(string Type, Cell Position, bool ActivatesImmediately);
public sealed record InventoryItem(StoredPowerUpType Type, int Count);
public sealed record GameplayEvent(GameEventType Type, string Data);

public sealed record GameSnapshot(string GameId, long Revision, GameStatus Status, string DungeonName,
    DungeonMode Mode, int? DungeonId, Difficulty? Difficulty, int? Seed, PathfindingAlgorithm Pathfinding,
    int Rows, int Columns, IReadOnlyList<Cell> Walls, Cell Entrance, Cell Exit, bool ExitOpen,
    PlayerSnapshot Player, int CollectedKeys, int RequiredKeys, int TotalKeys, IReadOnlyList<KeySnapshot> RemainingKeys,
    IReadOnlyList<GuardSnapshot> Guards, IReadOnlyList<GroundPowerUp> GroundPowerUps, IReadOnlyList<InventoryItem> Inventory,
    long TurnCount, IReadOnlyList<GameplayEvent> Events, DateTimeOffset CreatedAt, DateTimeOffset LastAccessedAt,
    Guid RunId, int CaptureCount, long? FinalScore);
