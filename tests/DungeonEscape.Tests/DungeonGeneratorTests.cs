using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class DungeonGeneratorTests
{
    [Theory]
    [InlineData(9, 9)]
    [InlineData(10, 18)]
    [InlineData(19, 14)]
    [InlineData(49, 49)]
    public void GeneratedDungeonsHaveReachableDistinctPlacementsAndPassageLoops(int rows, int columns)
    {
        var generator = new DungeonGenerator();
        var pathFinder = new PathFinder();
        for (int seed = 0; seed < 12; seed++)
        {
            Maze maze = generator.Generate(rows, columns, seed);
            Assert.Equal(rows, maze.RowCount);
            Assert.Equal(columns, maze.ColumnCount);

            Assert.Equal(2, maze.Sets.Count);
            Assert.All(maze.Sets, set => Assert.Equal(2, set.Keys.Count));
            Assert.Single(maze.Guards);
            Assert.Equal(4, maze.Items.Count);
            Coordinate[] placements =
            [
                maze.Entrance, maze.Exit,
                .. maze.Keys.Select(key => key.Location),
                .. maze.Items.Select(item => item.Location),
                .. maze.Guards.Select(guard => guard.StartingLocation)
            ];
            Assert.Equal(placements.Length, placements.Distinct().Count());
            Assert.All(placements, location => Assert.True(pathFinder.HasPath(maze, maze.Entrance, location)));

            int passageEdges = 0;
            for (int row = 0; row < rows; row++)
            {
                for (int column = 0; column < columns; column++)
                {
                    if (maze.IsWall(new Coordinate(row, column)))
                    {
                        continue;
                    }

                    if (row + 1 < rows && !maze.IsWall(new Coordinate(row + 1, column)))
                    {
                        passageEdges++;
                    }

                    if (column + 1 < columns && !maze.IsWall(new Coordinate(row, column + 1)))
                    {
                        passageEdges++;
                    }
                }
            }

            Assert.True(passageEdges >= rows * columns - maze.Walls.Count);
        }
    }

    [Theory]
    [InlineData(8, 9, "rows")]
    [InlineData(9, 50, "columns")]
    [InlineData(9, 0, "columns")]
    [InlineData(int.MaxValue, 9, "rows")]
    public void InvalidDimensionsAreRejectedBeforeStartingTheGame(int rows, int columns, string parameter)
    {
        var engine = new GameEngine(new Player("Prisoner", new Coordinate(0, 0), new Inventory()));
        Assert.Throws<ArgumentOutOfRangeException>(parameter, () => engine.StartGeneratedMaze(rows, columns, 0));
        Assert.Equal(GameStatus.NotStarted, engine.Status);
    }

    [Fact]
    public void DifferentSeedsProduceDifferentLayouts()
    {
        var generator = new DungeonGenerator();
        Maze first = generator.Generate(15, 15, 123);
        Maze repeated = generator.Generate(15, 15, 123);
        Maze different = generator.Generate(15, 15, 456);

        Assert.Equal(first.Walls, repeated.Walls);
        Assert.False(first.Walls.SequenceEqual(different.Walls));
    }

    [Theory]
    [InlineData(9, 9, 1)]
    [InlineData(13, 16, 456)]
    [InlineData(49, 49, -51)]
    public void PlayerCanEscapeWithAnActiveGuardAndEarnAKeySetReward(int rows, int columns, int seed)
    {
        var engine = new GameEngine(new Player("Prisoner", new Coordinate(0, 0), new Inventory()));
        engine.StartGeneratedMaze(rows, columns, seed);
        Maze maze = engine.ActiveMaze;
        Coordinate[] route = new PathFinder().FindPath(maze, maze.Exit, maze.Entrance).Reverse().ToArray();
        for (int index = 1; index < route.Length; index++)
        {
            TurnResult turn = engine.MovePlayer(DirectionTo(route[index - 1], route[index]));
            Assert.True(turn.TurnConsumed);
            Assert.NotEqual(TurnOutcome.Captured, turn.Outcome);
        }

        Assert.Equal(GameStatus.MazeCompleted, engine.Status);
        Assert.True(maze.Sets[0].IsRewardClaimed);
        int lives = engine.Player.Lives;
        var inventory = engine.Player.Inventory.PowerUps;
        engine.StartMaze(1);
        Assert.Equal("The Cellar", engine.ActiveMaze.Name);
        Assert.Equal(lives, engine.Player.Lives);
        Assert.Equal(inventory, engine.Player.Inventory.PowerUps);
    }

    private static Direction DirectionTo(Coordinate from, Coordinate to) =>
        (to.Row - from.Row, to.Column - from.Column) switch
        {
            (-1, 0) => Direction.Up,
            (1, 0) => Direction.Down,
            (0, -1) => Direction.Left,
            (0, 1) => Direction.Right,
            _ => throw new ArgumentException("The coordinates must be adjacent.")
        };
}
