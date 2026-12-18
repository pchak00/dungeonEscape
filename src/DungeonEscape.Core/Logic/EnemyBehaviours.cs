using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

internal sealed class HunterBehaviour(IPathfinder pathfinder, Random random) : IEnemyBehaviour
{
    // Preserve the random legal-neighbor fallback of the predefined guards.
    private static readonly Direction[] FallbackOrder = [Direction.Down, Direction.Up, Direction.Right, Direction.Left];

    public EnemyTurnDecision Decide(Maze maze, Guard guard, Coordinate playerLocation)
    {
        IReadOnlyList<Coordinate> path = pathfinder.FindPath(maze, guard.Location, playerLocation);
        if (path.Count > 0)
        {
            return new EnemyTurnDecision(path.Count > 1 ? path[1] : null);
        }

        Span<Coordinate> candidates = stackalloc Coordinate[FallbackOrder.Length];
        int count = 0;
        foreach (Direction direction in FallbackOrder)
        {
            if (GridMovement.GetDestination(maze, guard.Location, direction) is Coordinate neighbor
                && !maze.IsWall(neighbor))
            {
                candidates[count++] = neighbor;
            }
        }

        return new EnemyTurnDecision(count > 0 ? candidates[random.Next(count)] : null);
    }
}

internal sealed class SentinelBehaviour(IPathfinder pathfinder) : IEnemyBehaviour
{
    public EnemyTurnDecision Decide(Maze maze, Guard guard, Coordinate playerLocation)
    {
        int patrolIndex = guard.PatrolIndex;
        if (HasLineOfSight(maze, guard.Location, playerLocation, guard.DetectionRadius))
        {
            return new EnemyTurnDecision(pathfinder.FindNextStep(maze, guard.Location, playerLocation),
                SentinelMode.Pursuit, patrolIndex);
        }

        if (guard.Location == guard.PatrolRoute[patrolIndex])
        {
            patrolIndex = (patrolIndex + 1) % guard.PatrolRoute.Count;
        }

        Coordinate target = guard.PatrolRoute[patrolIndex];
        Coordinate? destination = maze.IsWall(target) ? null : pathfinder.FindNextStep(maze, guard.Location, target);
        return new EnemyTurnDecision(destination, SentinelMode.Patrol, patrolIndex);
    }

    private static bool HasLineOfSight(Maze maze, Coordinate origin, Coordinate target, int radius)
    {
        int rows = Math.Abs(target.Row - origin.Row);
        int columns = Math.Abs(target.Column - origin.Column);
        if ((long)rows + columns > radius)
        {
            return false;
        }

        int rowDirection = Math.Sign(target.Row - origin.Row);
        int columnDirection = Math.Sign(target.Column - origin.Column);
        int row = origin.Row;
        int column = origin.Column;
        int rowSteps = 0;
        int columnSteps = 0;
        while (rowSteps < rows || columnSteps < columns)
        {
            // Compare the ray's next horizontal and vertical grid crossings using exact integers.
            long rowCrossing = (2L * rowSteps + 1) * columns;
            long columnCrossing = (2L * columnSteps + 1) * rows;
            if (rowCrossing == columnCrossing
                && (maze.IsWall(new Coordinate(row + rowDirection, column))
                    || maze.IsWall(new Coordinate(row, column + columnDirection))))
            {
                return false; // A ray cannot pass through the corner of a wall.
            }

            if (rowCrossing <= columnCrossing)
            {
                row += rowDirection;
                rowSteps++;
            }

            if (columnCrossing <= rowCrossing)
            {
                column += columnDirection;
                columnSteps++;
            }

            if (maze.IsWall(new Coordinate(row, column)))
            {
                return false;
            }
        }

        return true;
    }
}

internal sealed class WraithBehaviour(IPathfinder pathfinder) : IEnemyBehaviour
{
    public EnemyTurnDecision Decide(Maze maze, Guard guard, Coordinate playerLocation) =>
        guard.SkipNextEligibleTurn
            ? new EnemyTurnDecision(null)
            : new EnemyTurnDecision(pathfinder.FindNextStep(maze, guard.Location, playerLocation),
                SkipNextEligibleTurn: true);
}
