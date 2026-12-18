using System.Diagnostics;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

/// <summary>Breadth-first search on an orthogonal, uniform-cost grid.</summary>
public sealed class PathFinder : IPathfinder
{
    public IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination) =>
        FindPath(maze, start, destination, out _);

    public PathSearchResult AnalyzePath(Maze maze, Coordinate start, Coordinate destination)
    {
        long startedAt = Stopwatch.GetTimestamp();
        IReadOnlyList<Coordinate> path = FindPath(maze, start, destination, out int explored);
        return new PathSearchResult(path, explored, Stopwatch.GetElapsedTime(startedAt));
    }

    public bool HasPath(Maze maze, Coordinate start, Coordinate destination) =>
        FindPath(maze, start, destination).Count > 0;

    public Coordinate? FindNextStep(Maze maze, Coordinate start, Coordinate destination) =>
        GridPath.FindNextStep(this, maze, start, destination);

    internal static IReadOnlyList<Coordinate> FindPathToFarthestCell(bool[,] passages, Coordinate start)
    {
        Dictionary<Coordinate, Coordinate> previous = Explore(
            passages.GetLength(0), passages.GetLength(1), start,
            location => passages[location.Row, location.Column], null, out Coordinate farthest, out _);
        return GridPath.Build(start, farthest, previous);
    }

    private static IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination, out int explored)
    {
        GridPath.ValidateEndpoints(maze, start, destination);
        Dictionary<Coordinate, Coordinate> previous = Explore(
            maze.RowCount, maze.ColumnCount, start, location => !maze.IsWall(location), destination, out _, out explored);
        return previous.ContainsKey(destination) ? GridPath.Build(start, destination, previous) : [];
    }

    private static Dictionary<Coordinate, Coordinate> Explore(
        int rows, int columns, Coordinate start, Func<Coordinate, bool> isWalkable,
        Coordinate? destination, out Coordinate lastVisited, out int explored)
    {
        var frontier = new Queue<Coordinate>();
        var previous = new Dictionary<Coordinate, Coordinate> { [start] = start };
        frontier.Enqueue(start);
        lastVisited = start;
        explored = 0;

        while (frontier.TryDequeue(out Coordinate current))
        {
            lastVisited = current;
            explored++;
            if (current == destination)
            {
                break;
            }

            foreach (Coordinate neighbor in GridMovement.WalkableNeighbors(rows, columns, current, isWalkable))
            {
                if (previous.TryAdd(neighbor, current))
                {
                    frontier.Enqueue(neighbor);
                }
            }
        }

        return previous;
    }
}
