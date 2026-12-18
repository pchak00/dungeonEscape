using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public sealed class PathFinder
{
    // The Java search tries these neighbors in order, which determines how guards chase.
    private static readonly Direction[] SearchOrder =
        [Direction.Up, Direction.Right, Direction.Down, Direction.Left];

    public IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination)
    {
        ArgumentNullException.ThrowIfNull(maze);
        EnsureTraversable(maze, start, nameof(start));
        EnsureTraversable(maze, destination, nameof(destination));

        var route = new Stack<Coordinate>();
        var visited = new bool[maze.RowCount, maze.ColumnCount];
        route.Push(start);
        visited[start.Row, start.Column] = true;

        while (route.TryPeek(out Coordinate current))
        {
            if (current == destination)
            {
                return Array.AsReadOnly(route.Reverse().ToArray());
            }

            Coordinate? next = FindUnvisitedNeighbor(maze, current, visited);
            if (next is Coordinate neighbor)
            {
                visited[neighbor.Row, neighbor.Column] = true;
                route.Push(neighbor);
            }
            else
            {
                route.Pop();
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

    private static Coordinate? FindUnvisitedNeighbor(Maze maze, Coordinate origin, bool[,] visited)
    {
        foreach (Direction direction in SearchOrder)
        {
            if (GridMovement.GetDestination(maze, origin, direction) is Coordinate neighbor
                && !visited[neighbor.Row, neighbor.Column]
                && !maze.IsWall(neighbor))
            {
                return neighbor;
            }
        }

        return null;
    }

    private static void EnsureTraversable(Maze maze, Coordinate location, string parameterName)
    {
        if (!maze.IsInBounds(location) || maze.IsWall(location))
        {
            throw new ArgumentException("The location must be inside the maze and clear of walls.", parameterName);
        }
    }
}
