using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Services;

internal sealed class GameSession(string id, GameEngine engine, DungeonSelection selection,
    PathfindingAlgorithm pathfinding, DateTimeOffset createdAt)
{
    private long turnCount;
    private GameplayEvent[] events = [];

    internal string Id { get; } = id;
    private DateTimeOffset CreatedAt { get; } = createdAt;
    internal SemaphoreSlim Gate { get; } = new(1, 1);
    internal bool Removed { get; set; }
    internal DateTimeOffset LastAccessedAt { get; set; } = createdAt;
    internal long Revision { get; private set; }

    internal GameOperation Move(Direction? direction)
    {
        if (direction is not Direction move || !Enum.IsDefined(move))
        {
            return GameOperation.Invalid("Choose up, down, left, or right.");
        }

        return engine.Status == GameStatus.Playing
            ? FinishTurn(engine.MovePlayer(move))
            : DungeonCompleted();
    }

    internal GameOperation UsePowerUp(PowerUpRequest request)
    {
        if (engine.Status != GameStatus.Playing)
        {
            return DungeonCompleted();
        }

        return request switch
        {
            { Type: StoredPowerUpType.StunGuard, GuardId: int guardId, Target: null } when guardId > 0 =>
                FinishTurn(engine.UseStunPowerUp(guardId)),
            { Type: StoredPowerUpType.RemoveWall, GuardId: null, Target: { Row: >= 0, Column: >= 0 } cell } =>
                FinishTurn(engine.UseRemoveWallPowerUp(new Coordinate(cell.Row, cell.Column))),
            _ => GameOperation.Invalid("Choose a stored power-up and supply only its guard ID or wall coordinates.")
        };
    }

    internal GameOperation Restart()
    {
        engine.RestartMaze();
        turnCount = 0;
        Revision++;
        events = [new GameplayEvent(GameEventType.MazeRestarted, "manual")];
        return new GameOperation(Snapshot());
    }

    internal GameOperation NextDungeon(DungeonSelection? next)
    {
        if (engine.Status != GameStatus.MazeCompleted)
        {
            return GameOperation.Conflict("dungeon-in-progress", "Escape the current dungeon before starting another.");
        }

        if (GameEngineFactory.ValidateSelection(next) is { } error)
        {
            return GameOperation.Invalid(error);
        }

        GameEngineFactory.StartDungeon(engine, next!);
        selection = next!;
        turnCount = 0;
        Revision++;
        events = [];
        return new GameOperation(Snapshot());
    }

    internal GameSnapshot Snapshot()
    {
        Maze maze = engine.ActiveMaze;
        Player player = engine.Player;
        Inventory inventory = player.Inventory;
        return new GameSnapshot(Id, Revision, engine.Status, maze.Name, selection.Mode!.Value, selection.DungeonId,
            selection.Difficulty, engine.GenerationSeed, pathfinding, maze.RowCount, maze.ColumnCount,
            maze.Walls.Select(wall => Position(wall.Location)).ToArray(), Position(maze.Entrance), Position(maze.Exit),
            engine.MeetsExitRequirement, new PlayerSnapshot(player.Name, Position(player.Location), player.Lives),
            engine.CollectedKeys, engine.RequiredKeys, engine.TotalKeys,
            maze.Keys.Where(key => !key.IsFound).Select(key => new KeySnapshot(key.Name, Position(key.Location))).ToArray(),
            maze.Guards.Select((guard, index) => new GuardSnapshot(index + 1, guard.Type, Position(guard.Location),
                guard.StunTurnsRemaining, guard.Type == EnemyType.Sentinel ? guard.Mode : null)).ToArray(),
            maze.Items.Select(ToGroundPowerUp).ToArray(),
            Enum.GetValues<StoredPowerUpType>().Select(type => new InventoryItem(type, inventory.CountPowerUps(type))).ToArray(),
            turnCount, events, CreatedAt, LastAccessedAt);
    }

    private GameOperation FinishTurn(TurnResult result)
    {
        if (!result.TurnConsumed)
        {
            return result.Error switch
            {
                TurnError.OutOfBounds => GameOperation.Invalid("That move would take you outside the dungeon."),
                TurnError.BlockedByWall => GameOperation.Invalid("A wall blocks that move."),
                TurnError.WallNotFound => GameOperation.Invalid("There is no wall at that position."),
                TurnError.InvalidGuardNumber => GameOperation.Invalid("Choose a guard in the current dungeon."),
                TurnError.PowerUpUnavailable => GameOperation.Conflict("power-up-unavailable", "That power-up is unavailable."),
                _ => throw new InvalidOperationException("The invalid turn did not report a known reason.")
            };
        }

        turnCount++;
        Revision++;
        events = result.Events.Select(item => new GameplayEvent(item.Type, item.Data)).ToArray();
        return new GameOperation(Snapshot());
    }

    private static GameOperation DungeonCompleted() =>
        GameOperation.Conflict("dungeon-completed", "This dungeon is complete. Restart it or choose another.");

    private static Cell Position(Coordinate coordinate) => new(coordinate.Row, coordinate.Column);

    private static GroundPowerUp ToGroundPowerUp(IItem item) => item switch
    {
        InstantPowerUp instant => new GroundPowerUp(instant.Type.ToString(), Position(instant.Location), true),
        StoredPowerUp stored => new GroundPowerUp(stored.Type.ToString(), Position(stored.Location), false),
        _ => throw new InvalidOperationException("Unknown ground power-up.")
    };
}
