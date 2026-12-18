using System.Text.Json;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Persistence;
using DungeonEscape.Core.Scoring;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Services;

internal sealed class GameSession(string token, GameEngine engine, GameSessionRow row, GameplayEvent[] events,
    DateTime nowUtc)
{
    internal CompletedRunRow? CompletedRun { get; private set; }

    internal void SaveSnapshot(DateTime savedUtc)
    {
        row.Snapshot = GameStateJson.Serialize(engine.CaptureState());
        row.SnapshotVersion = SessionSnapshot.Version;
        row.Status = engine.Status;
        row.EventsJson = JsonSerializer.Serialize(events);
        row.LastAccessedUtc = savedUtc;
        row.LastUpdatedUtc = savedUtc;
    }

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
        BeginRun();
        row.Revision++;
        events = [new GameplayEvent(GameEventType.MazeRestarted, "manual")];
        return new GameOperation();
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
        row.Mode = next!.Mode!.Value;
        row.Difficulty = next.Difficulty;
        BeginRun();
        row.Revision++;
        events = [];
        return new GameOperation();
    }

    internal GameSnapshot Snapshot()
    {
        Maze maze = engine.ActiveMaze;
        Player player = engine.Player;
        Inventory inventory = player.Inventory;
        return new GameSnapshot(token, row.Revision, engine.Status, maze.Name, row.Mode, DungeonId,
            row.Difficulty, engine.GenerationSeed, row.Pathfinding, maze.RowCount, maze.ColumnCount,
            maze.Walls.Select(wall => Position(wall.Location)).ToArray(), Position(maze.Entrance), Position(maze.Exit),
            engine.MeetsExitRequirement, new PlayerSnapshot(player.Name, Position(player.Location), player.Lives),
            engine.CollectedKeys, engine.RequiredKeys, engine.TotalKeys,
            maze.Keys.Where(key => !key.IsFound).Select(key => new KeySnapshot(key.Name, Position(key.Location))).ToArray(),
            maze.Guards.Select((guard, index) => new GuardSnapshot(index + 1, guard.Type, Position(guard.Location),
                guard.StunTurnsRemaining, guard.Type == EnemyType.Sentinel ? guard.Mode : null)).ToArray(),
            maze.Items.OrderBy(item => item.Location.Row).ThenBy(item => item.Location.Column).Select(ToGroundPowerUp).ToArray(),
            Enum.GetValues<StoredPowerUpType>().Select(type => new InventoryItem(type, inventory.CountPowerUps(type))).ToArray(),
            row.TurnCount, events, AsUtc(row.CreatedUtc), AsUtc(row.LastAccessedUtc), row.CurrentRunId, row.CaptureCount, row.FinalScore);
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

        row.TurnCount++;
        row.Revision++;
        if (result.Outcome == TurnOutcome.Captured)
        {
            row.CaptureCount++;
            if (result.Events.Any(item => item.Type == GameEventType.MazeRestarted))
            {
                BeginRun();
            }
        }
        else if (result.Outcome == TurnOutcome.MazeEscaped)
        {
            CompletedRun = RecordEscape();
        }

        events = result.Events.Select(item => new GameplayEvent(item.Type, item.Data)).ToArray();
        return new GameOperation();
    }

    private int? DungeonId => row.Mode == DungeonMode.Predefined ? engine.ActiveMazeId : null;

    private void BeginRun()
    {
        row.CurrentRunId = Guid.NewGuid();
        row.TurnCount = 0;
        row.CaptureCount = 0;
        row.FinalScore = null;
    }

    private CompletedRunRow RecordEscape()
    {
        long score = RunScoring.Calculate(engine.CollectedKeys, engine.Player.Lives,
            row.TurnCount, row.CaptureCount, row.Difficulty);
        row.FinalScore = score;
        DungeonConfiguration? configuration = engine.Generation?.Configuration;
        return new CompletedRunRow
        {
            RunId = row.CurrentRunId,
            SessionId = row.Id,
            PlayerName = engine.Player.Name,
            DungeonName = engine.ActiveMaze.Name,
            DungeonId = DungeonId,
            Mode = row.Mode,
            Difficulty = row.Difficulty,
            Seed = engine.GenerationSeed,
            GenerationConfiguration = configuration is not null
                ? JsonSerializer.Serialize(configuration)
                : JsonSerializer.Serialize(new { DungeonId, engine.ActiveMaze.RowCount, engine.ActiveMaze.ColumnCount }),
            ScoringVersion = RunScoring.Version,
            Pathfinding = row.Pathfinding,
            CollectedKeys = engine.CollectedKeys,
            RequiredKeys = engine.RequiredKeys,
            TurnCount = row.TurnCount,
            CaptureCount = row.CaptureCount,
            RemainingLives = engine.Player.Lives,
            Score = score,
            Ranked = row.Mode == DungeonMode.Procedural && row.Difficulty is { } difficulty
                && configuration == DungeonDifficulties.GetConfiguration(difficulty),
            CompletedUtc = nowUtc
        };
    }

    private static DateTimeOffset AsUtc(DateTime timestamp) => DateTime.SpecifyKind(timestamp, DateTimeKind.Utc);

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
