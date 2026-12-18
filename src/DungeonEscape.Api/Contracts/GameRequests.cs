using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Contracts;

public enum DungeonMode { Predefined, Procedural, Classic }
public enum PathfindingAlgorithm { Bfs, AStar }

public sealed record DungeonSelection(DungeonMode? Mode, int? DungeonId = null, Difficulty? Difficulty = null,
    int? Seed = null, int? Rows = null, int? Columns = null);

public sealed record CreateGameRequest(string? PlayerName, DungeonSelection? Dungeon, PathfindingAlgorithm? Pathfinding = null);
public sealed record MoveRequest(Direction? Direction, long? ExpectedRevision);
public sealed record PowerUpRequest(StoredPowerUpType? Type, long? ExpectedRevision, int? GuardId = null, Cell? Target = null);
public sealed record RestartRequest(long? ExpectedRevision);
public sealed record NextDungeonRequest(long? ExpectedRevision, DungeonSelection? Dungeon);
