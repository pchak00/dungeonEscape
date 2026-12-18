using System.Diagnostics;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

/// <summary>A* search using Manhattan distance on an orthogonal, uniform-cost grid.</summary>
public sealed class AStarPathfinder : IPathfinder
{
    public IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination) =>
        FindPath(maze, start, destination, out _);

    public PathSearchResult AnalyzePath(Maze maze, Coordinate start, Coordinate destination)
    {
        long startedAt = Stopwatch.GetTimestamp();
        IReadOnlyList<Coordinate> path = FindPath(maze, start, destination, out int explored);
        return new PathSearchResult(path, explored, Stopwatch.GetElapsedTime(startedAt));
    }

    private static IReadOnlyList<Coordinate> FindPath(Maze maze, Coordinate start, Coordinate destination, out int explored)
    {
        GridPath.ValidateEndpoints(maze, start, destination);
        var frontier = new PriorityQueue<(Coordinate Cell, int Cost), (long Estimate, long Remaining, long Order)>();
        var bestCosts = new Dictionary<Coordinate, int> { [start] = 0 };
        var previous = new Dictionary<Coordinate, Coordinate>();
        long order = 0;
        long initialEstimate = ManhattanDistance(start, destination);
        frontier.Enqueue((start, 0), (initialEstimate, initialEstimate, order++));
        explored = 0;

        while (frontier.TryDequeue(out var entry, out _))
        {
            (Coordinate current, int currentCost) = entry;
            if (currentCost != bestCosts[current])
            {
                continue;
            }

            explored++;
            if (current == destination)
            {
                return GridPath.Build(start, destination, previous);
            }

            int nextCost = currentCost + 1;
            foreach (Coordinate neighbor in GridMovement.WalkableNeighbors(maze, current))
            {
                if (bestCosts.TryGetValue(neighbor, out int knownCost) && nextCost >= knownCost)
                {
                    continue;
                }

                bestCosts[neighbor] = nextCost;
                previous[neighbor] = current;
                long remaining = ManhattanDistance(neighbor, destination);
                frontier.Enqueue((neighbor, nextCost), (nextCost + remaining, remaining, order++));
            }
        }

        return [];
    }

    private static long ManhattanDistance(Coordinate from, Coordinate to) =>
        Math.Abs((long)from.Row - to.Row) + Math.Abs((long)from.Column - to.Column);
}
