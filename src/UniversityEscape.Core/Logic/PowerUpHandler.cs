using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

internal sealed class PowerUpHandler
{
    internal const int GuardStunTurns = 5;
    private readonly Random random = new();

    internal void CollectAtPlayer(Maze maze, Player player, List<GameEvent> events)
    {
        foreach (IItem item in maze.GetItemsAt(player.Location))
        {
            switch (item)
            {
                case InstantPowerUp instant:
                    ApplyInstant(maze, player, instant, events);
                    break;
                case StoredPowerUp stored:
                    maze.RemoveItem(stored);
                    player.CollectPowerUp(stored);
                    events.Add(new GameEvent(GameEventType.PowerUpCollected, stored.Type.ToString()));
                    break;
            }
        }
    }

    internal void GrantSetRewards(Maze maze, Player player, List<GameEvent> events)
    {
        foreach (AssignmentSet set in maze.Sets)
        {
            if (!set.IsComplete || set.IsRewardClaimed)
            {
                continue;
            }

            StoredPowerUpType type = random.Next(2) == 0 ? StoredPowerUpType.StunGuard : StoredPowerUpType.RemoveWall;
            player.CollectPowerUp(new StoredPowerUp(type, player.Location));
            set.MarkRewardClaimed();
            events.Add(new GameEvent(GameEventType.SetCompleted, set.Name));
            events.Add(new GameEvent(GameEventType.RewardGranted, type.ToString()));
        }
    }

    private void ApplyInstant(Maze maze, Player player, InstantPowerUp powerUp, List<GameEvent> events)
    {
        switch (powerUp.Type)
        {
            case InstantPowerUpType.ExtraLife:
                player.IncrementLife();
                break;
            case InstantPowerUpType.GetAssignment:
                Assignment[] uncollected = maze.Assignments.Where(assignment => !assignment.IsFound).ToArray();
                if (uncollected.Length > 0)
                {
                    Assignment assignment = uncollected[random.Next(uncollected.Length)];
                    assignment.Set.CollectAssignment(assignment);
                    events.Add(new GameEvent(GameEventType.AssignmentCollected, assignment.Name));
                }

                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(powerUp), powerUp.Type, "Unknown instant power-up.");
        }

        maze.RemoveItem(powerUp);
        events.Add(new GameEvent(GameEventType.PowerUpUsed, powerUp.Type.ToString()));
    }
}
