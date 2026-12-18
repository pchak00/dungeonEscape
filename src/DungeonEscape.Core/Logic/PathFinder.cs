using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public sealed class PathFinder
{
    // Prefer these directions when more than one shortest route is available.
    private static readonly Direction[] SearchOrder =
        [Direction.Down, Direction.Left, Direction.Up, Direction.Right];

    public IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination)
    {
        ArgumentNullException.ThrowIfNull(maze);
        EnsureTraversable(maze, start, nameof(start));
        EnsureTraversable(maze, destination, nameof(destination));

        var frontier = new Queue<Coordinate>();
        var previous = new Dictionary<Coordinate, Coordinate> { [start] = start };
        frontier.Enqueue(start);

        while (frontier.TryDequeue(out Coordinate current))
        {
            if (current == destination)
            {
                return BuildPath(start, destination, previous);
            }

            foreach (Direction direction in SearchOrder)
            {
                if (GridMovement.GetDestination(maze, current, direction) is Coordinate neighbor
                    && !maze.IsWall(neighbor)
                    && previous.TryAdd(neighbor, current))
                {
                    frontier.Enqueue(neighbor);
                }
            }
        }

        return [];
    }

    public bool HasPath(Maze maze, Coordinate start, Coordinate destination) =>
        FindPath(maze, start, destination).Count > 0;

    public Coordinate? FindNextStep(Maze maze, Coordinate start, Coordinate destination)
    {
        IReadOnlyList<Coordinate> path = FindPath(maze, start, destination);
        return path.Count > 1 ? path[1] : null;
    }

    private static IReadOnlyList<Coordinate> BuildPath(
        Coordinate start, Coordinate destination, Dictionary<Coordinate, Coordinate> previous)
    {
        var route = new Stack<Coordinate>();
        for (Coordinate step = destination; step != start; step = previous[step])
        {
            route.Push(step);
        }

        route.Push(start);
        return Array.AsReadOnly(route.ToArray());
    }

    private static void EnsureTraversable(Maze maze, Coordinate location, string parameterName)
    {
        if (!maze.IsInBounds(location) || maze.IsWall(location))
        {
            throw new ArgumentException("The location must be inside the maze and clear of walls.", parameterName);
        }
    }
}
