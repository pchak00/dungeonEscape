using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

const int warmupPasses = 30;
const int passesPerSample = 10;
const int samples = 9;
int[] seeds = [-317, 17, 2026];
int[] sizes = [11, 21, 31, DungeonConfiguration.MaximumDimension];
IPathfinder bfs = new PathFinder();
IPathfinder aStar = new AStarPathfinder();
var generator = new ProceduralDungeonGenerator();

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine($"{RuntimeInformation.FrameworkDescription} | {RuntimeInformation.OSDescription} | {RuntimeInformation.ProcessArchitecture}");
Console.WriteLine($"Seeds {string.Join(", ", seeds)} | {warmupPasses} warm-up passes | {samples} samples of {passesPerSample} passes");
Console.WriteLine("Grid     Pairs   Moves avg   BFS nodes   A* nodes   BFS µs   A* µs   BFS/A*");

foreach (int size in sizes)
{
    var config = new DungeonConfiguration(size, size, keyCount: 8, hunterCount: 1, sentinelCount: 1, wraithCount: 1,
        startingLives: 3, requiredKeyPercentage: 70, powerUpCount: 4, sentinelDetectionRadius: 5,
        extraPassagePercentage: 12);
    var queries = new List<SearchQuery>();
    foreach (int seed in seeds)
    {
        Maze maze = generator.Generate(new DungeonGeneration(seed, config));
        queries.Add(new SearchQuery(maze, maze.Entrance, maze.Exit));
        queries.Add(new SearchQuery(maze, maze.Entrance, maze.Keys[0].Location));
        queries.Add(new SearchQuery(maze, maze.Keys[2].Location, maze.Keys[5].Location));
    }

    int totalLength = 0;
    int bfsNodes = 0;
    int aStarNodes = 0;
    foreach (SearchQuery query in queries)
    {
        PathSearchResult first = bfs.AnalyzePath(query.Maze, query.Start, query.Destination);
        PathSearchResult second = aStar.AnalyzePath(query.Maze, query.Start, query.Destination);
        if (first.PathLength is not int length || second.PathLength != length)
        {
            throw new InvalidOperationException($"Searches did not agree on a reachable optimal path for grid {size}.");
        }

        totalLength += length;
        bfsNodes += first.ExploredNodes;
        aStarNodes += second.ExploredNodes;
    }

    Measure(bfs, queries, warmupPasses);
    Measure(aStar, queries, warmupPasses);
    var bfsTimes = new double[samples];
    var aStarTimes = new double[samples];
    for (int sample = 0; sample < samples; sample++)
    {
        if (sample % 2 == 0)
        {
            bfsTimes[sample] = Measure(bfs, queries, passesPerSample);
            aStarTimes[sample] = Measure(aStar, queries, passesPerSample);
        }
        else
        {
            aStarTimes[sample] = Measure(aStar, queries, passesPerSample);
            bfsTimes[sample] = Measure(bfs, queries, passesPerSample);
        }
    }

    Array.Sort(bfsTimes);
    Array.Sort(aStarTimes);
    double bfsMedian = bfsTimes[samples / 2];
    double aStarMedian = aStarTimes[samples / 2];
    Console.WriteLine($"{size,2}×{size,-2} {queries.Count,7} {totalLength / (double)queries.Count,11:F1}"
        + $" {bfsNodes / (double)queries.Count,11:F1} {aStarNodes / (double)queries.Count,10:F1}"
        + $" {bfsMedian,8:F2} {aStarMedian,8:F2} {bfsMedian / aStarMedian,8:F2}");
}

static double Measure(IPathfinder pathfinder, List<SearchQuery> queries, int passes)
{
    long start = Stopwatch.GetTimestamp();
    for (int pass = 0; pass < passes; pass++)
    {
        foreach (SearchQuery query in queries)
        {
            _ = pathfinder.FindPath(query.Maze, query.Start, query.Destination);
        }
    }

    return Stopwatch.GetElapsedTime(start).TotalMicroseconds / (passes * queries.Count);
}

internal sealed record SearchQuery(Maze Maze, Coordinate Start, Coordinate Destination);
