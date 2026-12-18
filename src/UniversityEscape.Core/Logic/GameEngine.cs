using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public sealed class GameEngine
{
    private readonly MazeFactory mazeFactory = new();
    private readonly PathFinder pathFinder = new();
    private readonly GuardController guardController;
    private readonly PowerUpHandler powerUpHandler = new();
    private Maze? activeMaze;
    private int activeMazeId;

    public GameEngine(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!player.HasLivesRemaining)
        {
            throw new ArgumentException("The player must have at least one life.", nameof(player));
        }

        Player = player;
        guardController = new GuardController(pathFinder);
    }

    public Player Player { get; }
    public GameStatus Status { get; private set; }
    public int? ActiveMazeId => activeMaze is null ? null : activeMazeId;
    public Maze ActiveMaze => activeMaze ?? throw new InvalidOperationException("No maze has started.");
    public int TotalAssignments => ActiveMaze.Assignments.Count;
    public int CollectedAssignments => ActiveMaze.Sets.Sum(set => set.CollectedCount);
    public bool MeetsExitRequirement => 2L * CollectedAssignments >= TotalAssignments;

    public void StartMaze(int mazeId)
    {
        if (Status == GameStatus.Playing)
        {
            throw new InvalidOperationException("Complete the active maze before starting another one.");
        }

        Maze maze = mazeFactory.CreateMaze(mazeId);
        if (!IsMazeValid(maze, maze.Entrance))
        {
            throw new InvalidOperationException("The new maze contains an unreachable object or exit.");
        }

        AttachPlayer(maze);
        activeMazeId = mazeId;
        Status = GameStatus.Playing;
    }

    public bool IsMazeValid(Maze maze, Coordinate origin)
    {
        ArgumentNullException.ThrowIfNull(maze);
        IEnumerable<IMazeObject> objects = maze.Guards.Cast<IMazeObject>().Concat(maze.Items).Concat(maze.Assignments);
        return pathFinder.HasPath(maze, origin, maze.Exit)
            && objects.All(item => pathFinder.HasPath(maze, origin, item.Location));
    }

    public TurnResult MovePlayer(Direction direction)
    {
        Maze maze = GetPlayingMaze();
        if (GridMovement.GetDestination(maze, Player.Location, direction) is not Coordinate destination)
        {
            return new TurnResult(TurnError.OutOfBounds);
        }

        if (maze.IsWall(destination))
        {
            return new TurnResult(TurnError.BlockedByWall);
        }

        maze.MovePlayer(Player, destination);
        return CompleteTurn(maze, [new GameEvent(GameEventType.PlayerMoved, direction.ToString())]);
    }

    public TurnResult UseStunPowerUp(int guardNumber)
    {
        Maze maze = GetPlayingMaze();
        StoredPowerUp? powerUp = FindStoredPowerUp(StoredPowerUpType.StunGuard);
        if (powerUp is null)
        {
            return new TurnResult(TurnError.PowerUpUnavailable);
        }

        IReadOnlyList<Guard> guards = maze.Guards;
        if (guardNumber < 1 || guardNumber > guards.Count)
        {
            return new TurnResult(TurnError.InvalidGuardNumber);
        }

        guards[guardNumber - 1].Stun(PowerUpHandler.GuardStunTurns);
        return ConsumePowerUp(maze, powerUp);
    }

    public TurnResult UseRemoveWallPowerUp(Coordinate target)
    {
        Maze maze = GetPlayingMaze();
        StoredPowerUp? powerUp = FindStoredPowerUp(StoredPowerUpType.RemoveWall);
        if (powerUp is null)
        {
            return new TurnResult(TurnError.PowerUpUnavailable);
        }

        if (!maze.IsInBounds(target) || !maze.IsWall(target))
        {
            return new TurnResult(TurnError.WallNotFound);
        }

        maze.RemoveWall(maze.GetWallAt(target));
        return ConsumePowerUp(maze, powerUp);
    }

    private StoredPowerUp? FindStoredPowerUp(StoredPowerUpType type) =>
        Player.Inventory.PowerUps.FirstOrDefault(item => item.Type == type);

    private TurnResult ConsumePowerUp(Maze maze, StoredPowerUp powerUp)
    {
        Player.ConsumePowerUp(powerUp);
        return CompleteTurn(maze, [new GameEvent(GameEventType.PowerUpUsed, powerUp.Type.ToString())]);
    }

    private TurnResult CompleteTurn(Maze maze, List<GameEvent> events)
    {
        foreach (Assignment assignment in maze.GetAssignmentsAt(Player.Location))
        {
            if (assignment.Set.CollectAssignment(assignment))
            {
                events.Add(new GameEvent(GameEventType.AssignmentCollected, assignment.Name));
            }
        }

        powerUpHandler.CollectAtPlayer(maze, Player, events);
        powerUpHandler.GrantSetRewards(maze, Player, events);

        if (maze.GetGuardsAt(Player.Location).Count > 0)
        {
            return CapturePlayer(maze, events);
        }

        if (Player.Location == maze.Exit && MeetsExitRequirement)
        {
            Status = GameStatus.MazeCompleted;
            events.Add(new GameEvent(GameEventType.MazeCompleted));
            return new TurnResult(TurnOutcome.MazeEscaped, events);
        }

        foreach (Guard guard in maze.Guards)
        {
            guardController.TakeTurn(maze, guard);
            if (guard.Location == Player.Location)
            {
                return CapturePlayer(maze, events);
            }
        }

        return new TurnResult(TurnOutcome.Success, events);
    }

    private TurnResult CapturePlayer(Maze maze, List<GameEvent> events)
    {
        Player.DecrementLife();
        events.Add(new GameEvent(GameEventType.PlayerCaptured));
        if (Player.HasLivesRemaining)
        {
            maze.MovePlayer(Player, maze.Entrance);
            foreach (Guard guard in maze.Guards)
            {
                guard.Reset();
            }
        }
        else
        {
            Maze freshMaze = mazeFactory.CreateMaze(activeMazeId);
            AttachPlayer(freshMaze);
            Player.ClearInventory();
            Player.ResetLives();
            events.Add(new GameEvent(GameEventType.MazeRestarted));
        }

        return new TurnResult(TurnOutcome.Captured, events);
    }

    private void AttachPlayer(Maze maze)
    {
        activeMaze?.RemovePlayer(Player);
        maze.AddPlayer(Player);
        activeMaze = maze;
    }

    private Maze GetPlayingMaze()
    {
        if (Status != GameStatus.Playing)
        {
            throw new InvalidOperationException("The player can only act while a maze is in progress.");
        }

        return ActiveMaze;
    }
}
