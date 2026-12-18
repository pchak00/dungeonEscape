using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class PathfindingAlgorithmTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FindsTheKnownShortestDetourAndReportsDiagnostics(bool useAStar)
    {
        IPathfinder pathfinder = CreatePathfinder(useAStar);
        var maze = new Maze("Detour", 3, 5, new(0, 0), new(0, 4));
        maze.AddWall(new Wall(new(0, 2)));
        maze.AddWall(new Wall(new(1, 2)));

        PathSearchResult result = pathfinder.AnalyzePath(maze, maze.Entrance, maze.Exit);
        Assert.Equal(8, result.PathLength);
        Assert.InRange(result.ExploredNodes, result.Path.Count, 13);
        Assert.True(result.Elapsed >= TimeSpan.Zero);
        Assert.Equal(result.Path, pathfinder.FindPath(maze, maze.Entrance, maze.Exit));
        AssertValidPath(maze, maze.Entrance, maze.Exit, result.Path);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HandlesUnreachableAndIdenticalEndpointsAndRejectsInvalidCoordinates(bool useAStar)
    {
        IPathfinder pathfinder = CreatePathfinder(useAStar);
        var maze = new Maze("Separate", 3, 3, new(0, 0), new(2, 2));
        for (int row = 0; row < maze.RowCount; row++)
        {
            maze.AddWall(new Wall(new(row, 1)));
        }

        PathSearchResult unreachable = pathfinder.AnalyzePath(maze, maze.Entrance, maze.Exit);
        Assert.Empty(unreachable.Path);
        Assert.Null(unreachable.PathLength);
        Assert.Equal(3, unreachable.ExploredNodes);

        PathSearchResult same = pathfinder.AnalyzePath(maze, maze.Exit, maze.Exit);
        Assert.Equal(maze.Exit, Assert.Single(same.Path));
        Assert.Equal(0, same.PathLength);
        Assert.Equal(1, same.ExploredNodes);
        Assert.Throws<ArgumentException>("start", () => pathfinder.FindPath(maze, new(3, 0), maze.Exit));
        Assert.Throws<ArgumentException>("destination", () => pathfinder.FindPath(maze, maze.Entrance, new(0, 3)));
        Assert.Throws<ArgumentException>("destination", () => pathfinder.FindPath(maze, maze.Entrance, new(1, 1)));
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Normal)]
    [InlineData(Difficulty.Hard)]
    public void BfsAndAStarReturnEquivalentOptimalLengthsOnGeneratedGrids(Difficulty difficulty)
    {
        var generator = new ProceduralDungeonGenerator();
        var bfs = new PathFinder();
        var aStar = new AStarPathfinder();
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(difficulty);
        foreach (int seed in new[] { -852, 0, 6, 991, int.MaxValue })
        {
            Maze maze = generator.Generate(new DungeonGeneration(seed, configuration));
            foreach (Coordinate target in maze.Keys.Select(key => key.Location).Append(maze.Exit))
            {
                IReadOnlyList<Coordinate> bfsPath = bfs.FindPath(maze, maze.Entrance, target);
                IReadOnlyList<Coordinate> aStarPath = aStar.FindPath(maze, maze.Entrance, target);
                AssertValidPath(maze, maze.Entrance, target, bfsPath);
                AssertValidPath(maze, maze.Entrance, target, aStarPath);
                Assert.Equal(bfsPath.Count, aStarPath.Count);
            }
        }
    }

    [Fact]
    public void EngineAcceptsAStarForGuardMovement()
    {
        var engine = new GameEngine(new Player("Tester", new(0, 0), new Inventory()), null, null,
            pathfinder: new AStarPathfinder());
        engine.StartMaze(1);
        Maze maze = engine.ActiveMaze;
        Guard hunter = maze.Guards[0];
        hunter.Location = new(2, 0);
        foreach (Guard other in maze.Guards.Skip(1))
        {
            other.Stun(1);
        }

        Assert.Equal(TurnOutcome.Success, engine.MovePlayer(Direction.Right).Outcome);
        Assert.Equal(new Coordinate(1, 0), hunter.Location);
    }

    private static IPathfinder CreatePathfinder(bool useAStar) => useAStar ? new AStarPathfinder() : new PathFinder();

    private static void AssertValidPath(Maze maze, Coordinate start, Coordinate target, IReadOnlyList<Coordinate> path)
    {
        Assert.Equal(start, path[0]);
        Assert.Equal(target, path[^1]);
        Assert.All(path, cell =>
        {
            Assert.True(maze.IsInBounds(cell));
            Assert.False(maze.IsWall(cell));
        });

        for (int index = 1; index < path.Count; index++)
        {
            int rowSteps = Math.Abs(path[index].Row - path[index - 1].Row);
            int columnSteps = Math.Abs(path[index].Column - path[index - 1].Column);
            Assert.Equal(1, rowSteps + columnSteps);
        }
    }
}
