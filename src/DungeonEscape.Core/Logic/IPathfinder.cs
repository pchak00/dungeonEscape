using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public interface IPathfinder
{
    /// <summary>Returns a shortest walkable route including both endpoints, or an empty route if unreachable.</summary>
    /// <exception cref="ArgumentException">Either endpoint is outside the grid or on a wall.</exception>
    IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination);

    /// <summary>Runs the same search and measures the elapsed time and the number of examined nodes.</summary>
    PathSearchResult AnalyzePath(Maze maze, Coordinate start, Coordinate destination);
}

public sealed record PathSearchResult(IReadOnlyList<Coordinate> Path, int ExploredNodes, TimeSpan Elapsed)
{
    /// <summary>Length in moves, or null when the destination could not be reached.</summary>
    public int? PathLength => Path.Count == 0 ? null : Path.Count - 1;
}

internal static class GridPath
{
    internal static IReadOnlyList<Coordinate> Build(Coordinate start, Coordinate destination,
        Dictionary<Coordinate, Coordinate> previous)
    {
        var route = new Stack<Coordinate>();
        for (Coordinate step = destination; step != start; step = previous[step])
        {
            route.Push(step);
        }

        route.Push(start);
        return Array.AsReadOnly(route.ToArray());
    }

    internal static void ValidateEndpoints(Maze maze, Coordinate start, Coordinate destination)
    {
        ArgumentNullException.ThrowIfNull(maze);
        EnsureTraversable(maze, start, nameof(start));
        EnsureTraversable(maze, destination, nameof(destination));
    }

    internal static Coordinate? FindNextStep(this IPathfinder pathfinder, Maze maze,
        Coordinate start, Coordinate destination)
    {
        IReadOnlyList<Coordinate> path = pathfinder.FindPath(maze, start, destination);
        return path.Count > 1 ? path[1] : null;
    }

    private static void EnsureTraversable(Maze maze, Coordinate location, string parameterName)
    {
        if (!maze.IsInBounds(location) || maze.IsWall(location))
        {
            throw new ArgumentException("The location must be inside the maze and clear of walls.", parameterName);
        }
    }
}
