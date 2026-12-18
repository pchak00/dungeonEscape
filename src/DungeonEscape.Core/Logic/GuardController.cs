using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public enum GuardTurnResult
{
    Moved,
    Stayed
}

public sealed class GuardController
{
    private readonly Dictionary<EnemyType, IEnemyBehaviour> behaviours;

    public GuardController(PathFinder pathFinder, Random? random = null) : this((IPathfinder)pathFinder, random)
    {
    }

    public GuardController(IPathfinder pathFinder, Random? random = null)
    {
        ArgumentNullException.ThrowIfNull(pathFinder);
        behaviours = new Dictionary<EnemyType, IEnemyBehaviour>
        {
            [EnemyType.Hunter] = new HunterBehaviour(pathFinder, random ?? new Random()),
            [EnemyType.Sentinel] = new SentinelBehaviour(pathFinder),
            [EnemyType.Wraith] = new WraithBehaviour(pathFinder)
        };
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

        EnemyTurnDecision decision = behaviours[guard.Type].Decide(maze, guard, player.Location);
        guard.RestoreBehaviourState(decision.Mode, decision.PatrolIndex, decision.SkipNextEligibleTurn);
        if (decision.Destination is not Coordinate destination
            || !GridMovement.WalkableNeighbors(maze, guard.Location).Contains(destination))
        {
            return GuardTurnResult.Stayed;
        }

        guard.Location = destination;
        return GuardTurnResult.Moved;
    }
}
