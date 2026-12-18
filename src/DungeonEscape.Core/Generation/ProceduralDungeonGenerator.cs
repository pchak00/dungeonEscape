using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Generation;

public sealed class ProceduralDungeonGenerator : IDungeonGenerator
{
    private static readonly (int Row, int Column)[] Offsets = [(-1, 0), (0, 1), (1, 0), (0, -1)];
    private const int KeysPerSet = 2;
    private const int PowerUpVariety = 4;

    public Maze Generate(DungeonGeneration generation)
    {
        ArgumentNullException.ThrowIfNull(generation);
        DungeonConfiguration configuration = generation.Configuration;
        ArgumentNullException.ThrowIfNull(configuration);
        var random = new Random(generation.Seed);
        if (generation.Seed < 0)
        {
            // Seeded System.Random uses the magnitude. Offset the stream for negative inputs.
            random.Next();
        }

        var entrance = new Coordinate(1, 1);
        var floor = new bool[configuration.Rows, configuration.Columns];
        DungeonGenerator.CarvePassages(floor, entrance, random);
        AddExtraPassages(floor, configuration, random);

        Dictionary<Coordinate, int> distances = GetDistances(floor, entrance);
        Coordinate exit = distances.Keys
            .Where(cell => cell.Row % 2 == 1 && cell.Column % 2 == 1)
            .MaxBy(cell => (distances[cell], -cell.Row, -cell.Column));

        var maze = new Maze("Procedural Dungeon", configuration.Rows, configuration.Columns, entrance, exit);
        for (int row = 0; row < configuration.Rows; row++)
        {
            for (int column = 0; column < configuration.Columns; column++)
            {
                if (!floor[row, column])
                {
                    maze.AddWall(new Wall(new Coordinate(row, column)));
                }
            }
        }

        // Collect in grid order before shuffling so placement has a stable starting order.
        var available = new List<Coordinate>();
        for (int row = 1; row < configuration.Rows - 1; row++)
        {
            for (int column = 1; column < configuration.Columns - 1; column++)
            {
                var cell = new Coordinate(row, column);
                if (floor[row, column] && cell != entrance && cell != exit)
                {
                    available.Add(cell);
                }
            }
        }

        Coordinate[] positions = available.ToArray();
        random.Shuffle(positions);
        available = positions.ToList();
        PlaceEnemies(maze, configuration, floor, distances, available);
        PlacePowerUps(maze, configuration, distances, available);
        PlaceKeys(maze, configuration, available);
        return maze;
    }

    private static void AddExtraPassages(bool[,] floor, DungeonConfiguration configuration, Random random)
    {
        Coordinate[] passages = DungeonGenerator.GetClosedPassages(floor);
        random.Shuffle(passages);
        int count = (passages.Length * configuration.ExtraPassagePercentage + 99) / 100;
        foreach (Coordinate cell in passages.AsSpan(0, count))
        {
            floor[cell.Row, cell.Column] = true;
        }
    }

    private static Dictionary<Coordinate, int> GetDistances(bool[,] floor, Coordinate entrance)
    {
        var distances = new Dictionary<Coordinate, int> { [entrance] = 0 };
        var frontier = new Queue<Coordinate>();
        frontier.Enqueue(entrance);
        while (frontier.TryDequeue(out Coordinate current))
        {
            foreach (Coordinate neighbor in Neighbors(floor, current))
            {
                if (distances.TryAdd(neighbor, distances[current] + 1))
                {
                    frontier.Enqueue(neighbor);
                }
            }
        }

        return distances;
    }

    private static void PlaceEnemies(Maze maze, DungeonConfiguration configuration, bool[,] floor,
        Dictionary<Coordinate, int> distances, List<Coordinate> available)
    {
        EnemyType[] types = Enumerable.Repeat(EnemyType.Hunter, configuration.HunterCount)
            .Concat(Enumerable.Repeat(EnemyType.Sentinel, configuration.SentinelCount))
            .Concat(Enumerable.Repeat(EnemyType.Wraith, configuration.WraithCount)).ToArray();

        // Prefer cells at least a third of the way from the entrance without crowding the exit.
        int minimumDistance = distances[maze.Exit] / 3;
        Coordinate[] spawns = available.OrderBy(cell => distances[cell] < minimumDistance)
            .Take(types.Length).ToArray();
        for (int index = 0; index < types.Length; index++)
        {
            Coordinate spawn = spawns[index];
            if (types[index] == EnemyType.Sentinel)
            {
                Coordinate[] route = [spawn, .. Neighbors(floor, spawn)
                    .Where(cell => cell != maze.Entrance && cell != maze.Exit).Take(1)];
                maze.AddGuard(new Guard(spawn, EnemyType.Sentinel, route, configuration.SentinelDetectionRadius));
            }
            else
            {
                maze.AddGuard(new Guard(spawn, types[index]));
            }

            available.Remove(spawn);
        }
    }

    private static void PlacePowerUps(Maze maze, DungeonConfiguration configuration,
        Dictionary<Coordinate, int> distances, List<Coordinate> available)
    {
        Coordinate[] locations = available.OrderBy(cell => distances[cell])
            .Take(configuration.PowerUpCount).ToArray();
        for (int index = 0; index < locations.Length; index++)
        {
            Coordinate location = locations[index];
            IItem item = (index % PowerUpVariety) switch
            {
                0 => new StoredPowerUp(StoredPowerUpType.StunGuard, location),
                1 => new StoredPowerUp(StoredPowerUpType.RemoveWall, location),
                2 => new InstantPowerUp(InstantPowerUpType.ExtraLife, location),
                _ => new InstantPowerUp(InstantPowerUpType.KeyMagnet, location)
            };
            maze.AddItem(item);
            available.Remove(location);
        }
    }

    private static void PlaceKeys(Maze maze, DungeonConfiguration configuration, List<Coordinate> available)
    {
        for (int first = 0; first < configuration.KeyCount; first += KeysPerSet)
        {
            var set = new KeySet($"Set {first / KeysPerSet + 1}");
            maze.AddSet(set);
            int end = Math.Min(first + KeysPerSet, configuration.KeyCount);
            for (int index = first; index < end; index++)
            {
                maze.AddKey(new Key($"Dungeon Key {index + 1}", available[index], set));
            }
        }
    }

    private static IEnumerable<Coordinate> Neighbors(bool[,] floor, Coordinate cell)
    {
        foreach ((int rowOffset, int columnOffset) in Offsets)
        {
            int row = cell.Row + rowOffset;
            int column = cell.Column + columnOffset;
            if (IsInterior(floor, row, column) && floor[row, column])
            {
                yield return new Coordinate(row, column);
            }
        }
    }

    private static bool IsInterior(bool[,] floor, int row, int column) =>
        row > 0 && column > 0 && row < floor.GetLength(0) - 1 && column < floor.GetLength(1) - 1;
}
