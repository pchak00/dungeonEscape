using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Tests;

public sealed class ProceduralGameTests
{
    [Theory]
    [InlineData(Difficulty.Easy, 5, 2, 1)]
    [InlineData(Difficulty.Normal, 3, 6, 3)]
    [InlineData(Difficulty.Hard, 2, 12, 5)]
    public void EngineEnforcesTheConfiguredLivesAndGateThreshold(
        Difficulty difficulty, int startingLives, int requiredKeys, int enemyCount)
    {
        GameEngine engine = NewEngine();
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, new(0, 0)));
        engine.StartProceduralDungeon(DungeonDifficulties.GetConfiguration(difficulty), 374);
        Maze maze = engine.ActiveMaze;

        Assert.Equal(GameState.GeneratedMazeId, engine.ActiveMazeId);
        Assert.Equal(374, engine.Generation?.Seed);
        Assert.Equal(startingLives, engine.Player.Lives);
        Assert.True(engine.Player.Inventory.IsEmpty);
        Assert.Equal(enemyCount, maze.Guards.Count);
        Assert.Equal(requiredKeys, engine.RequiredKeys);
        Assert.False(engine.MeetsExitRequirement);

        foreach (Guard guard in maze.Guards)
        {
            guard.Stun(5);
        }

        (Coordinate approach, Direction enterExit) = MoveOnto(maze, maze.Exit, maze.Guards.Select(g => g.Location));
        Key[] keysAwayFromGate = maze.Keys.Where(key => key.Location != approach).ToArray();
        foreach (Key key in keysAwayFromGate.Take(requiredKeys - 1))
        {
            key.Set.CollectKey(key);
        }

        maze.MovePlayer(engine.Player, approach);
        Assert.Equal(TurnOutcome.Success, engine.MovePlayer(enterExit).Outcome);
        Assert.False(engine.MeetsExitRequirement);

        Key finalKey = Assert.Single(maze.Keys.Where(key => !key.IsFound).Take(1));
        finalKey.Set.CollectKey(finalKey);
        maze.MovePlayer(engine.Player, approach);
        Assert.Equal(TurnOutcome.MazeEscaped, engine.MovePlayer(enterExit).Outcome);
    }

    [Fact]
    public void OmittedSeedCanBeUsedToReplayTheGeneratedLayout()
    {
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(Difficulty.Easy);
        GameEngine engine = NewEngine();
        engine.StartProceduralDungeon(configuration);

        int seed = Assert.IsType<DungeonGeneration>(engine.Generation).Seed;
        GameEngine replay = NewEngine();
        replay.StartProceduralDungeon(configuration, seed);

        Assert.Equal(engine.ActiveMaze.Walls, replay.ActiveMaze.Walls);
        Assert.Equal(engine.ActiveMaze.Keys.Select(key => key.Location), replay.ActiveMaze.Keys.Select(key => key.Location));
    }

    [Fact]
    public void ResumingPreservesProgressAndExhaustingLivesRestoresTheSeededDungeon()
    {
        using var directory = new SaveDirectory();
        var persistence = new JsonGamePersistence(directory.Path);
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(Difficulty.Hard);
        GameEngine engine = NewEngine(persistence);
        engine.StartProceduralDungeon(configuration, -991);
        Maze initial = new ProceduralDungeonGenerator().Generate(engine.Generation!);
        Maze maze = engine.ActiveMaze;
        Wall removedWall = maze.Walls[0];
        maze.RemoveWall(removedWall);
        maze.RemoveItem(maze.Items[0]);
        foreach (Key key in maze.Sets[0].Keys)
        {
            key.Set.CollectKey(key);
        }

        maze.Sets[0].MarkRewardClaimed();
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, maze.Entrance));
        engine.Player.DecrementLife();

        (Coordinate target, Direction captureMove) = AdjacentFloor(maze, maze.Entrance);
        maze.MovePlayer(engine.Player, maze.Exit);
        maze.Guards[0].Location = target;
        maze.Guards[0].Stun(2);
        persistence.SaveGame(new GameState(maze, engine.Generation!, engine.Status));

        GameEngine resumed = Assert.IsType<GameEngine>(GameEngine.ResumeGame(persistence));
        Assert.Equal(engine.Generation, resumed.Generation);
        Assert.Equal(resumed.ActiveMaze.Exit, resumed.Player.Location);
        Assert.Equal(1, resumed.Player.Lives);
        Assert.False(resumed.ActiveMaze.IsWall(removedWall.Location));
        Assert.Equal(configuration.PowerUpCount - 1, resumed.ActiveMaze.Items.Count);
        Assert.Equal(2, resumed.CollectedKeys);
        Assert.True(resumed.ActiveMaze.Sets[0].IsRewardClaimed);
        Assert.Single(resumed.Player.Inventory.PowerUps);
        Assert.Equal(target, resumed.ActiveMaze.Guards[0].Location);
        Assert.Equal(2, resumed.ActiveMaze.Guards[0].StunTurnsRemaining);

        resumed.ActiveMaze.MovePlayer(resumed.Player, resumed.ActiveMaze.Entrance);
        TurnResult attemptedMove = resumed.MovePlayer(captureMove);
        Assert.Equal(TurnOutcome.Captured, attemptedMove.Outcome);
        Assert.Contains(attemptedMove.Events, item => item.Type == GameEventType.MazeRestarted);
        Assert.Equal(engine.Generation, resumed.Generation);
        Assert.Equal(configuration.StartingLives, resumed.Player.Lives);
        Assert.Equal(resumed.ActiveMaze.Entrance, resumed.Player.Location);
        Assert.Equal(0, resumed.CollectedKeys);
        Assert.True(resumed.Player.Inventory.IsEmpty);
        Assert.Equal(initial.Walls, resumed.ActiveMaze.Walls);
        Assert.Equal(initial.Guards.Select(g => (g.Type, g.Location)),
            resumed.ActiveMaze.Guards.Select(g => (g.Type, g.Location)));
        Assert.Equal(configuration.StartingLives, persistence.LoadGame()?.Maze.Player?.Lives);
    }

    private static (Coordinate, Direction) MoveOnto(Maze maze, Coordinate target, IEnumerable<Coordinate> occupied)
    {
        var neighbors = new (int Row, int Column, Direction Direction)[]
        {
            (target.Row - 1, target.Column, Direction.Down), (target.Row + 1, target.Column, Direction.Up),
            (target.Row, target.Column - 1, Direction.Right), (target.Row, target.Column + 1, Direction.Left)
        };
        foreach ((int row, int column, Direction direction) in neighbors)
        {
            if (row >= 0 && column >= 0)
            {
                var cell = new Coordinate(row, column);
                if (maze.IsInBounds(cell) && !maze.IsWall(cell) && !occupied.Contains(cell))
                {
                    return (cell, direction);
                }
            }
        }

        throw new InvalidOperationException("No unoccupied route to the target.");
    }

    private static (Coordinate, Direction) AdjacentFloor(Maze maze, Coordinate target)
    {
        (Coordinate neighbor, Direction approach) = MoveOnto(maze, target, []);
        Direction direction = approach switch
        {
            Direction.Down => Direction.Up,
            Direction.Up => Direction.Down,
            Direction.Right => Direction.Left,
            _ => Direction.Right
        };
        return (neighbor, direction);
    }

    private static GameEngine NewEngine(IGamePersistence? persistence = null) =>
        new(new Player("Tester", new(0, 0), new Inventory()), persistence);

    private sealed class SaveDirectory : IDisposable
    {
        private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dungeon-procedural-tests-");
        public string Path => System.IO.Path.Combine(directory.FullName, "game.json");
        public void Dispose() => directory.Delete(recursive: true);
    }
}
