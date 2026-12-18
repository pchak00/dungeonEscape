using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public interface IEnemyBehaviour
{
    EnemyTurnDecision Decide(Maze maze, Guard guard, Coordinate playerLocation);
}

public readonly record struct EnemyTurnDecision(
    Coordinate? Destination, SentinelMode Mode = SentinelMode.Patrol, int PatrolIndex = 0,
    bool SkipNextEligibleTurn = false);
