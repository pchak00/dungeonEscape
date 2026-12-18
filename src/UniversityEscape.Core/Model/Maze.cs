namespace UniversityEscape.Core.Model;

public sealed class Maze
{
    private readonly CellType[,] grid;
    private readonly List<Wall> walls = [];
    private readonly List<Guard> guards = [];
    private readonly List<IItem> items = [];
    private readonly List<AssignmentSet> sets = [];
    private readonly List<Assignment> assignments = [];

    public Maze(string name, int rowCount, int columnCount, Coordinate entrance, Coordinate exit)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(rowCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columnCount);

        Name = name;
        RowCount = rowCount;
        ColumnCount = columnCount;
        EnsureInBounds(entrance);
        EnsureInBounds(exit);
        Entrance = entrance;
        Exit = exit;

        grid = new CellType[rowCount, columnCount];
        grid[exit.Row, exit.Column] = CellType.Exit;
        grid[entrance.Row, entrance.Column] = CellType.Entrance;
    }

    public string Name { get; }
    public int RowCount { get; }
    public int ColumnCount { get; }
    public Coordinate Entrance { get; }
    public Coordinate Exit { get; }
    public Player? Player { get; private set; }
    public IReadOnlyList<Wall> Walls => Array.AsReadOnly(walls.ToArray());
    public IReadOnlyList<Guard> Guards => Array.AsReadOnly(guards.ToArray());
    public IReadOnlyList<IItem> Items => Array.AsReadOnly(items.ToArray());
    public IReadOnlyList<AssignmentSet> Sets => Array.AsReadOnly(sets.ToArray());
    public IReadOnlyList<Assignment> Assignments => Array.AsReadOnly(assignments.ToArray());

    public bool IsInBounds(Coordinate location) => location.Row < RowCount && location.Column < ColumnCount;

    public CellType GetCellTypeAt(Coordinate location)
    {
        EnsureInBounds(location);
        return grid[location.Row, location.Column];
    }

    public bool IsWall(Coordinate location) => GetCellTypeAt(location) == CellType.Wall;

    public Wall GetWallAt(Coordinate location)
    {
        if (!IsWall(location))
        {
            throw new InvalidOperationException("There is no wall at that location.");
        }

        return walls.First(wall => wall.Location == location);
    }

    public void AddWall(Wall wall)
    {
        ArgumentNullException.ThrowIfNull(wall);
        Coordinate location = wall.Location;
        if (GetCellTypeAt(location) != CellType.Floor || HasOccupant(location))
        {
            throw new InvalidOperationException("Walls can only be placed on unoccupied floor cells.");
        }

        walls.Add(wall);
        grid[location.Row, location.Column] = CellType.Wall;
    }

    public void RemoveWall(Wall wall)
    {
        ArgumentNullException.ThrowIfNull(wall);
        RemoveRegistered(walls, wall);
        grid[wall.Location.Row, wall.Location.Column] = CellType.Floor;
    }

    public void RemoveAllWalls()
    {
        foreach (Wall wall in walls)
        {
            grid[wall.Location.Row, wall.Location.Column] = CellType.Floor;
        }

        walls.Clear();
    }

    public void AddPlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (Player is not null)
        {
            throw new InvalidOperationException("The maze already has a player.");
        }

        player.Location = Entrance;
        Player = player;
    }

    public void MovePlayer(Player player, Coordinate destination)
    {
        EnsureRegisteredPlayer(player);
        if (IsWall(destination))
        {
            throw new InvalidOperationException("The player cannot move onto a wall.");
        }

        player.Location = destination;
    }

    public void RemovePlayer(Player player)
    {
        EnsureRegisteredPlayer(player);
        Player = null;
    }

    public void AddGuard(Guard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        EnsureWalkable(guard.Location);
        AddUnique(guards, guard);
    }

    public void RemoveGuard(Guard guard) => RemoveRegistered(guards, guard);

    public void RemoveAllGuards() => guards.Clear();

    public void AddItem(IItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        EnsureWalkable(item.Location);
        AddUnique(items, item);
    }

    public void RemoveItem(IItem item) => RemoveRegistered(items, item);

    public void RemoveAllItems() => items.Clear();

    public void AddSet(AssignmentSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (set.Maze is not null)
        {
            throw new InvalidOperationException("The assignment set is already registered in a maze.");
        }

        sets.Add(set);
        set.Maze = this;
    }

    public void RemoveSet(AssignmentSet set)
    {
        RemoveAllInSet(set);
        sets.Remove(set);
        set.Maze = null;
    }

    public void RemoveAllInSet(AssignmentSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        if (!sets.Contains(set))
        {
            throw new InvalidOperationException("The assignment set is not registered in this maze.");
        }

        foreach (Assignment assignment in set.Assignments)
        {
            RemoveAssignment(assignment);
        }
    }

    public void AddAssignment(Assignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        if (!sets.Contains(assignment.Set))
        {
            throw new ArgumentException("Register the assignment's set first.", nameof(assignment));
        }

        EnsureWalkable(assignment.Location);
        AddUnique(assignments, assignment);
        assignment.Set.AddAssignment(assignment);
    }

    public void RemoveAssignment(Assignment assignment)
    {
        RemoveRegistered(assignments, assignment);
        assignment.Set.RemoveAssignment(assignment);
    }

    public IReadOnlyList<Guard> GetGuardsAt(Coordinate location)
    {
        EnsureInBounds(location);
        return Array.AsReadOnly(guards.Where(guard => guard.Location == location).ToArray());
    }

    public IReadOnlyList<Assignment> GetAssignmentsAt(Coordinate location)
    {
        EnsureInBounds(location);
        return Array.AsReadOnly(assignments.Where(assignment => assignment.Location == location).ToArray());
    }

    public IReadOnlyList<IItem> GetItemsAt(Coordinate location) =>
        Array.AsReadOnly(items.Where(item => item.Location == location).ToArray());

    public bool HasPlayerAt(Coordinate location) => Player?.Location == location;

    public bool HasOccupant(Coordinate location)
    {
        EnsureInBounds(location);
        return HasPlayerAt(location)
            || guards.Any(guard => guard.Location == location)
            || assignments.Any(assignment => assignment.Location == location)
            || items.Any(item => item.Location == location);
    }

    private void EnsureInBounds(Coordinate location)
    {
        if (!IsInBounds(location))
        {
            throw new ArgumentOutOfRangeException(nameof(location), location, "The coordinate is outside the maze.");
        }
    }

    private void EnsureWalkable(Coordinate location)
    {
        if (IsWall(location))
        {
            throw new ArgumentException("An object cannot be placed on a wall.", nameof(location));
        }
    }

    private void EnsureRegisteredPlayer(Player player)
    {
        ArgumentNullException.ThrowIfNull(player);
        if (Player != player)
        {
            throw new InvalidOperationException("The player is not registered in this maze.");
        }
    }

    private static void AddUnique<T>(List<T> elements, T element) where T : class
    {
        ArgumentNullException.ThrowIfNull(element);
        if (elements.Contains(element))
        {
            throw new InvalidOperationException("This object is already registered in the maze.");
        }

        elements.Add(element);
    }

    private static void RemoveRegistered<T>(List<T> elements, T element) where T : class
    {
        ArgumentNullException.ThrowIfNull(element);
        if (!elements.Remove(element))
        {
            throw new InvalidOperationException("This object is not registered in the maze.");
        }
    }
}
