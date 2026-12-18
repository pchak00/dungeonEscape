using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public enum GuardTurnResult
{
    Moved,
    Stayed
}

public sealed class GuardController
{
    private static readonly Direction[] FallbackOrder =
        [Direction.Down, Direction.Up, Direction.Right, Direction.Left];

    private readonly PathFinder pathFinder;
    private readonly Random random;

    public GuardController(PathFinder pathFinder, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(pathFinder);
        this.pathFinder = pathFinder;
        this.random = random ?? new Random();
    }

    public GuardTurnResult TakeTurn(Maze maze, Guard guard)
    {
        ArgumentNullException.ThrowIfNull(maze);
        ArgumentNullException.ThrowIfNull(guard);
        Player player = maze.Player ?? throw new InvalidOperationException("The maze has no player.");
        if (!maze.Guards.Contains(guard))
        {
            throw new ArgumentException("The guard is not registered in this maze.", nameof(guard));
        }

        if (guard.IsStunned)
        {
            guard.DecrementStunTurn();
            return GuardTurnResult.Stayed;
        }

        Coordinate? next = pathFinder.FindNextStep(maze, guard.Location, player.Location)
            ?? ChooseFallback(maze, guard.Location);
        if (next is not Coordinate destination)
        {
            return GuardTurnResult.Stayed;
        }

        guard.Location = destination;
        return GuardTurnResult.Moved;
    }

    private Coordinate? ChooseFallback(Maze maze, Coordinate origin)
    {
        var candidates = new List<Coordinate>(FallbackOrder.Length);
        foreach (Direction direction in FallbackOrder)
        {
            if (GridMovement.GetDestination(maze, origin, direction) is Coordinate neighbor && !maze.IsWall(neighbor))
            {
                candidates.Add(neighbor);
            }
        }

        return candidates.Count > 0 ? candidates[random.Next(candidates.Count)] : null;
    }
}
