using System.Security.Cryptography;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Core.Logic;

public sealed class GameEngine
{
    private readonly MazeFactory mazeFactory = new();
    private readonly DungeonGenerator legacyDungeonGenerator = new();
    private readonly GuardController guardController;
    private readonly PowerUpHandler powerUpHandler;
    private readonly IDungeonGenerator dungeonGenerator;
    private readonly IGamePersistence? persistence;
    private Maze? activeMaze;
    private int activeMazeId;
    private int? legacyGenerationSeed;

    public GameEngine(Player player, IGamePersistence? persistence = null) : this(player, persistence, null)
    {
    }

    public GameEngine(Player player, IGamePersistence? persistence, IDungeonGenerator? dungeonGenerator,
        Random? gameplayRandom = null, IPathfinder? pathfinder = null)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (!player.HasLivesRemaining)
        {
            throw new ArgumentException("The player must have at least one life.", nameof(player));
        }

        Player = player;
        this.persistence = persistence;
        this.dungeonGenerator = dungeonGenerator ?? new ProceduralDungeonGenerator();
        gameplayRandom ??= new Random();
        guardController = new GuardController(pathfinder ?? new PathFinder(), gameplayRandom);
        powerUpHandler = new PowerUpHandler(gameplayRandom);
    }

    public Player Player { get; }
    public GameStatus Status { get; private set; }
    public int? ActiveMazeId => activeMaze is null ? null : activeMazeId;
    public DungeonGeneration? Generation { get; private set; }
    public int? GenerationSeed => Generation?.Seed ?? legacyGenerationSeed;
    public Maze ActiveMaze => activeMaze ?? throw new InvalidOperationException("No maze has started.");
    public int TotalKeys => ActiveMaze.Keys.Count;
    public int CollectedKeys => ActiveMaze.Sets.Sum(set => set.CollectedCount);
    public int RequiredKeys => Generation?.Configuration.RequiredKeys ?? (int)((TotalKeys + 1L) / 2);
    public bool MeetsExitRequirement => CollectedKeys >= RequiredKeys;

    public void StartMaze(int mazeId)
    {
        EnsureCanStart();
        StartMaze(mazeFactory.CreateMaze(mazeId), mazeId, null, null);
    }

    public void StartGeneratedMaze(int rows, int columns, int? seed = null)
    {
        EnsureCanStart();
        int actualSeed = seed ?? CreateSeed();
        StartMaze(legacyDungeonGenerator.Generate(rows, columns, actualSeed), GameState.GeneratedMazeId, actualSeed, null);
    }

    public void StartProceduralDungeon(DungeonConfiguration configuration, int? seed = null)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        EnsureCanStart();
        var generation = new DungeonGeneration(seed ?? CreateSeed(), configuration);
        StartMaze(GenerateMaze(generation), GameState.GeneratedMazeId, null, generation);
    }

    private void StartMaze(Maze maze, int mazeId, int? legacySeed, DungeonGeneration? generation)
    {
        ValidateInitialMaze(maze);
        AttachPlayer(maze);
        activeMazeId = mazeId;
        legacyGenerationSeed = legacySeed;
        Generation = generation;
        if (generation is not null)
        {
            Player.ClearInventory();
            Player.ResetLives(generation.Configuration.StartingLives);
        }

        Status = GameStatus.Playing;
        Autosave();
    }

    private static int CreateSeed() => BitConverter.ToInt32(RandomNumberGenerator.GetBytes(sizeof(int)));

    private Maze GenerateMaze(DungeonGeneration generation)
    {
        Maze maze = dungeonGenerator.Generate(generation);
        GameState.ValidateGeneratedMaze(maze, generation);
        return maze;
    }

    private void EnsureCanStart()
    {
        if (Status == GameStatus.Playing)
        {
            throw new InvalidOperationException("Complete the active maze before starting another one.");
        }
    }

    private void ValidateInitialMaze(Maze maze)
    {
        if (maze.Player is not null)
        {
            throw new InvalidOperationException("The new maze already has a player.");
        }

        if (!IsMazeValid(maze, maze.Entrance))
        {
            throw new InvalidOperationException("The new maze contains an unreachable object or exit.");
        }
    }

    public static GameEngine? ResumeGame(IGamePersistence persistence) => ResumeGame(persistence, null);

    public static GameEngine? ResumeGame(IGamePersistence persistence, IDungeonGenerator? dungeonGenerator,
        Random? gameplayRandom = null, IPathfinder? pathfinder = null)
    {
        ArgumentNullException.ThrowIfNull(persistence);
        if (persistence.LoadGame() is not { Status: GameStatus.Playing } savedGame)
        {
            return null;
        }

        return Restore(savedGame, persistence, dungeonGenerator, gameplayRandom, pathfinder);
    }

    public static GameEngine Restore(GameState savedGame, IGamePersistence? persistence = null,
        IDungeonGenerator? dungeonGenerator = null, Random? gameplayRandom = null, IPathfinder? pathfinder = null)
    {
        ArgumentNullException.ThrowIfNull(savedGame);
        Player player = savedGame.Maze.Player ?? throw new InvalidOperationException("The saved maze has no player.");
        return new GameEngine(player, persistence, dungeonGenerator, gameplayRandom, pathfinder)
        {
            activeMaze = savedGame.Maze,
            activeMazeId = savedGame.MazeId,
            Generation = savedGame.Generation,
            legacyGenerationSeed = savedGame.LegacyGenerationSeed,
            Status = savedGame.Status
        };
    }

    public bool IsMazeValid(Maze maze, Coordinate origin)
    {
        ArgumentNullException.ThrowIfNull(maze);
        if (!maze.IsInBounds(origin) || maze.IsWall(origin))
        {
            throw new ArgumentException("The origin must be inside the maze and clear of walls.", nameof(origin));
        }

        var reachable = new HashSet<Coordinate> { origin };
        var frontier = new Queue<Coordinate>();
        frontier.Enqueue(origin);
        while (frontier.TryDequeue(out Coordinate current))
        {
            foreach (Coordinate neighbor in GridMovement.WalkableNeighbors(maze, current))
            {
                if (reachable.Add(neighbor))
                {
                    frontier.Enqueue(neighbor);
                }
            }
        }

        IEnumerable<IMazeObject> objects = maze.Guards.Cast<IMazeObject>().Concat(maze.Items).Concat(maze.Keys);
        return reachable.Contains(maze.Exit) && objects.All(item => reachable.Contains(item.Location));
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
        TurnResult result = ResolveTurn(maze, events);
        Autosave();
        return result;
    }

    private TurnResult ResolveTurn(Maze maze, List<GameEvent> events)
    {
        foreach (Key key in maze.KeyMagnetsAt(Player.Location))
        {
            if (key.Set.CollectKey(key))
            {
                events.Add(new GameEvent(GameEventType.KeyCollected, key.Name));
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
        events.Add(new GameEvent(GameEventType.PlayerCaptured));
        if (Player.Lives == 1)
        {
            ResetMaze(maze);
            events.Add(new GameEvent(GameEventType.MazeRestarted));
        }
        else
        {
            Player.DecrementLife();
            maze.MovePlayer(Player, maze.Entrance);
            foreach (Guard guard in maze.Guards)
            {
                guard.Reset();
            }
        }

        return new TurnResult(TurnOutcome.Captured, events);
    }

    /// <summary>Restores the current dungeon's initial layout, inventory, and starting lives.</summary>
    public void RestartMaze()
    {
        ResetMaze(ActiveMaze);
        Autosave();
    }

    private void ResetMaze(Maze maze)
    {
        Maze freshMaze = CreateRestartMaze(maze);
        ValidateInitialMaze(freshMaze);
        AttachPlayer(freshMaze);
        Player.ClearInventory();
        Player.ResetLives(Generation?.Configuration.StartingLives ?? Player.DefaultLives);
        Status = GameStatus.Playing;
    }

    private Maze CreateRestartMaze(Maze maze)
    {
        if (Generation is { } generation)
        {
            return GenerateMaze(generation);
        }

        return legacyGenerationSeed is int seed
            ? legacyDungeonGenerator.Generate(maze.RowCount, maze.ColumnCount, seed)
            : mazeFactory.CreateMaze(activeMazeId);
    }

    private void AttachPlayer(Maze maze)
    {
        activeMaze?.RemovePlayer(Player);
        maze.AddPlayer(Player);
        activeMaze = maze;
    }

    public GameState CaptureState() => new(ActiveMaze, activeMazeId, Status, legacyGenerationSeed, Generation);

    private void Autosave() => persistence?.SaveGame(CaptureState());

    private Maze GetPlayingMaze()
    {
        if (Status != GameStatus.Playing)
        {
            throw new InvalidOperationException("The player can only act while a maze is in progress.");
        }

        return ActiveMaze;
    }
}
