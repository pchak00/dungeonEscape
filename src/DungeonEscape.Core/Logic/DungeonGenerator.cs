using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public sealed class DungeonGenerator
{
    public const int MinimumDimension = 9;
    public const int MaximumDimension = 49;

    private static readonly (int Row, int Column)[] RoomOffsets = [(-2, 0), (2, 0), (0, -2), (0, 2)];

    public Maze Generate(int rows, int columns, int seed)
    {
        ValidateDimensions(rows, columns);
        var random = new Random(seed);
        var passages = new bool[rows, columns];
        int roomRows = (rows - 1) / 2;
        int roomColumns = (columns - 1) / 2;
        var exit = new Coordinate(
            random.Next(2) == 0 ? 1 : 2 * roomRows - 1,
            random.Next(2) == 0 ? 1 : 2 * roomColumns - 1);

        CarvePassages(passages, exit, random);
        AddShortcuts(passages, roomRows * roomColumns, random);

        // Start closer to the exit than the guard so the player can outrun the chase on a shortest route.
        IReadOnlyList<Coordinate> route = PathFinder.FindPathToFarthestCell(passages, exit);
        int entranceIndex = (route.Count - 1) / 3;
        Coordinate entrance = route[entranceIndex];
        Coordinate guardSpawn = route[^1];
        Coordinate[] routePlacements = route.Skip(1).Take(entranceIndex - 1).ToArray();
        random.Shuffle(routePlacements);

        var ironKey = routePlacements[0];
        var secondIronKey = routePlacements[1];
        var maze = new Maze("Procedural Dungeon", rows, columns, entrance, exit);
        var available = new List<Coordinate>();
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                var location = new Coordinate(row, column);
                if (!passages[row, column])
                {
                    maze.AddWall(new Wall(location));
                }
                else if (location != entrance && location != exit && location != guardSpawn
                    && location != ironKey && location != secondIronKey)
                {
                    available.Add(location);
                }
            }
        }

        Coordinate[] placements = available.ToArray();
        random.Shuffle(placements);
        var iron = new KeySet("Iron");
        var bone = new KeySet("Bone");
        maze.AddSet(iron);
        maze.AddSet(bone);
        maze.AddKey(new Key("Iron Passage Key", ironKey, iron));
        maze.AddKey(new Key("Iron Gate Key", secondIronKey, iron));
        maze.AddKey(new Key("Bone Passage Key", placements[0], bone));
        maze.AddKey(new Key("Bone Vault Key", placements[1], bone));
        maze.AddGuard(new Guard(guardSpawn));
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.ExtraLife, placements[2]));
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.KeyMagnet, placements[3]));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.StunGuard, placements[4]));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.RemoveWall, placements[5]));
        return maze;
    }

    internal static void ValidateDimensions(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, MinimumDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rows, MaximumDimension);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, MinimumDimension);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(columns, MaximumDimension);
    }

    internal static void CarvePassages(bool[,] passages, Coordinate start, Random random)
    {
        var stack = new Stack<Coordinate>();
        passages[start.Row, start.Column] = true;
        stack.Push(start);
        Span<Coordinate> unvisited = stackalloc Coordinate[4];
        while (stack.TryPeek(out Coordinate current))
        {
            int count = 0;
            foreach ((int rowOffset, int columnOffset) in RoomOffsets)
            {
                int row = current.Row + rowOffset;
                int column = current.Column + columnOffset;
                if (row > 0 && row < passages.GetLength(0) - 1 && column > 0 && column < passages.GetLength(1) - 1
                    && !passages[row, column])
                {
                    unvisited[count++] = new Coordinate(row, column);
                }
            }

            if (count == 0)
            {
                stack.Pop();
                continue;
            }

            Coordinate next = unvisited[random.Next(count)];
            passages[(current.Row + next.Row) / 2, (current.Column + next.Column) / 2] = true;
            passages[next.Row, next.Column] = true;
            stack.Push(next);
        }
    }

    private static void AddShortcuts(bool[,] passages, int roomCount, Random random)
    {
        Coordinate[] walls = GetClosedPassages(passages);
        random.Shuffle(walls);
        int shortcutCount = Math.Min(walls.Length, Math.Max(1, roomCount / 20));
        foreach (Coordinate shortcut in walls.AsSpan(0, shortcutCount))
        {
            passages[shortcut.Row, shortcut.Column] = true;
        }
    }

    internal static Coordinate[] GetClosedPassages(bool[,] passages)
    {
        var candidates = new List<Coordinate>();
        for (int row = 1; row < passages.GetLength(0) - 1; row++)
        {
            for (int column = 1; column < passages.GetLength(1) - 1; column++)
            {
                if (passages[row, column])
                {
                    continue;
                }

                // Open walls between adjacent rooms to add loops while keeping the rest of the walls intact.
                bool connectsRooms = row % 2 == 0
                    ? passages[row - 1, column] && passages[row + 1, column] && column % 2 != 0
                    : passages[row, column - 1] && passages[row, column + 1] && column % 2 == 0;
                if (connectsRooms)
                {
                    candidates.Add(new Coordinate(row, column));
                }
            }
        }

        return candidates.ToArray();
    }
}
