using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class DungeonGenerationTests
{
    private readonly ProceduralDungeonGenerator generator = new();

    [Theory]
    [InlineData(int.MinValue)]
    [InlineData(0)]
    [InlineData(int.MaxValue)]
    public void IdenticalSeedsAndConfigurationsReproduceTheLayoutAndPlacements(int seed)
    {
        var generation = new DungeonGeneration(seed, DungeonDifficulties.GetConfiguration(Difficulty.Normal));
        Maze first = generator.Generate(generation);
        generator.Generate(generation with { Seed = 12345 });
        Maze second = new ProceduralDungeonGenerator().Generate(generation);

        Assert.Equal(first.Entrance, second.Entrance);
        Assert.Equal(first.Exit, second.Exit);
        Assert.Equal(first.Walls.Select(wall => wall.Location), second.Walls.Select(wall => wall.Location));
        Assert.Equal(first.Keys.Select(key => (key.Name, key.Location, key.Set.Name)),
            second.Keys.Select(key => (key.Name, key.Location, key.Set.Name)));
        Assert.Equal(first.Items.Select(ItemPlacement), second.Items.Select(ItemPlacement));
        Assert.Equal(first.Guards.Select(guard => (guard.Type, guard.Location, guard.DetectionRadius)),
            second.Guards.Select(guard => (guard.Type, guard.Location, guard.DetectionRadius)));
        for (int index = 0; index < first.Guards.Count; index++)
        {
            Assert.Equal(first.Guards[index].PatrolRoute, second.Guards[index].PatrolRoute);
        }
    }

    [Fact]
    public void RepresentativeSeedsChangeTheLayout()
    {
        var layouts = new HashSet<string>();
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(Difficulty.Easy);
        foreach (int seed in new[] { -27, -1, 0, 1, 53, 984, 1111 })
        {
            Maze maze = generator.Generate(new DungeonGeneration(seed, configuration));
            Assert.True(layouts.Add(string.Join(",", maze.Walls.Select(wall => wall.Location))));
        }
    }

    [Theory]
    [InlineData(Difficulty.Easy, 11, 1, 5, 2, 6)]
    [InlineData(Difficulty.Normal, 21, 3, 3, 6, 4)]
    [InlineData(Difficulty.Hard, 31, 5, 2, 12, 2)]
    public void PresetsProduceConnectedLayoutsWithLegalPlacementsAcrossOneHundredSeeds(
        Difficulty difficulty, int size, int enemyCount, int lives, int requiredKeys, int powerUps)
    {
        DungeonConfiguration configuration = DungeonDifficulties.GetConfiguration(difficulty);
        Assert.Equal(lives, configuration.StartingLives);
        Assert.Equal(requiredKeys, configuration.RequiredKeys);

        for (int seed = -50; seed < 50; seed++)
        {
            Maze maze = generator.Generate(new DungeonGeneration(seed, configuration));
            Assert.Equal(size, maze.RowCount);
            Assert.Equal(size, maze.ColumnCount);
            Assert.Equal(enemyCount, maze.Guards.Count);
            Assert.Equal(configuration.HunterCount, maze.Guards.Count(guard => guard.Type == EnemyType.Hunter));
            Assert.Equal(configuration.SentinelCount, maze.Guards.Count(guard => guard.Type == EnemyType.Sentinel));
            Assert.Equal(configuration.WraithCount, maze.Guards.Count(guard => guard.Type == EnemyType.Wraith));
            Assert.Equal(powerUps, maze.Items.Count);
            Assert.Equal(configuration.KeyCount, maze.Keys.Count);
            Assert.All(maze.Keys, key => Assert.Contains(key, key.Set.Keys));

            // Flood fill the static grid independently of the generator and the enemy pathfinders.
            HashSet<Coordinate> reachable = FloodFill(maze);
            Assert.Equal(maze.RowCount * maze.ColumnCount - maze.Walls.Count, reachable.Count);
            Coordinate[] placements = [maze.Entrance, maze.Exit, .. maze.Keys.Select(key => key.Location),
                .. maze.Guards.Select(guard => guard.Location), .. maze.Items.Select(item => item.Location)];
            Assert.Equal(placements.Length, placements.Distinct().Count());
            Assert.All(placements, location => Assert.Contains(location, reachable));
            Assert.All(maze.Guards.SelectMany(guard => guard.PatrolRoute),
                waypoint => Assert.Contains(waypoint, reachable));
        }
    }

    [Fact]
    public void SupportsRectangularDungeonsAndAddsConfigurableLoops()
    {
        var tree = new DungeonConfiguration(7, 13, 3, 1, 0, 0, 2, 70, 1, 1, 0);
        var withLoops = new DungeonConfiguration(7, 13, 3, 1, 0, 0, 2, 70, 1, 1, 20);
        Maze first = generator.Generate(new DungeonGeneration(81, tree));
        Maze second = generator.Generate(new DungeonGeneration(81, withLoops));

        Assert.Equal(7, second.RowCount);
        Assert.Equal(13, second.ColumnCount);
        Assert.Equal(3, withLoops.RequiredKeys);
        Assert.True(first.Walls.Count > second.Walls.Count);
        Assert.All(second.Walls, wall => Assert.Contains(wall, first.Walls));
    }

    [Fact]
    public void InvalidConfigurationsAreRejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(rows: 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(rows: 100));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(columns: 12));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(keys: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(hunters: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(lives: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(required: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(required: 101));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(powerUps: -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(radius: 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => Configuration(extraPassages: 101));
        Assert.Throws<ArgumentException>(() => Configuration(rows: 5, columns: 5, keys: 5));
        Assert.Throws<ArgumentException>(() => Configuration(hunters: int.MaxValue));
    }

    private static DungeonConfiguration Configuration(int rows = 11, int columns = 11, int keys = 4,
        int hunters = 1, int lives = 3, int required = 50, int powerUps = 1, int radius = 3, int extraPassages = 12) =>
        new(rows, columns, keys, hunters, 0, 0, lives, required, powerUps, radius, extraPassages);

    private static HashSet<Coordinate> FloodFill(Maze maze)
    {
        var visited = new HashSet<Coordinate> { maze.Entrance };
        var queue = new Queue<Coordinate>([maze.Entrance]);
        while (queue.TryDequeue(out Coordinate current))
        {
            foreach ((int rowDelta, int columnDelta) in new[] { (-1, 0), (0, 1), (1, 0), (0, -1) })
            {
                int row = current.Row + rowDelta;
                int column = current.Column + columnDelta;
                if (row < 0 || column < 0 || row >= maze.RowCount || column >= maze.ColumnCount)
                {
                    continue;
                }

                var neighbor = new Coordinate(row, column);
                if (!maze.IsWall(neighbor) && visited.Add(neighbor))
                {
                    queue.Enqueue(neighbor);
                }
            }
        }

        return visited;
    }

    private static (Coordinate, string) ItemPlacement(IItem item) => item switch
    {
        InstantPowerUp instant => (instant.Location, instant.Type.ToString()),
        StoredPowerUp stored => (stored.Location, stored.Type.ToString()),
        _ => throw new InvalidOperationException("Unexpected item.")
    };
}
