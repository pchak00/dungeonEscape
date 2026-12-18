namespace DungeonEscape.Core.Model;

public enum EnemyType
{
    Hunter,
    Sentinel,
    Wraith
}

public enum SentinelMode
{
    Patrol,
    Pursuit
}

public sealed class Guard : IMazeObject
{
    public Guard(Coordinate startingLocation) : this(startingLocation, EnemyType.Hunter)
    {
    }

    public Guard(Coordinate startingLocation, EnemyType type, IEnumerable<Coordinate>? patrolRoute = null,
        int detectionRadius = 0)
    {
        if (!Enum.IsDefined(type))
        {
            throw new ArgumentOutOfRangeException(nameof(type));
        }

        Coordinate[] route = patrolRoute?.ToArray() ?? [];
        if (type == EnemyType.Sentinel)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(detectionRadius);
            if (route.Length == 0 || route[0] != startingLocation)
            {
                throw new ArgumentException("The sentinel patrol route must begin at its starting location.",
                    nameof(patrolRoute));
            }
        }
        else if (route.Length > 0 || detectionRadius != 0)
        {
            throw new ArgumentException("Only a sentinel can have a patrol route and detection radius.");
        }

        StartingLocation = Location = startingLocation;
        Type = type;
        PatrolRoute = Array.AsReadOnly(route);
        DetectionRadius = detectionRadius;
    }

    public Coordinate StartingLocation { get; }
    public Coordinate Location { get; set; }
    public int StunTurnsRemaining { get; private set; }
    public bool IsStunned => StunTurnsRemaining > 0;

    public EnemyType Type { get; }
    public IReadOnlyList<Coordinate> PatrolRoute { get; }
    public int DetectionRadius { get; }
    public SentinelMode Mode { get; private set; }
    public int PatrolIndex { get; private set; }
    public bool SkipNextEligibleTurn { get; private set; }

    public void Stun(int turns)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(turns);
        StunTurnsRemaining = turns;
    }

    public void DecrementStunTurn()
    {
        if (IsStunned)
        {
            StunTurnsRemaining--;
        }
    }

    internal void RestoreBehaviourState(SentinelMode mode, int patrolIndex, bool skipNextEligibleTurn)
    {
        if (!Enum.IsDefined(mode) || (Type != EnemyType.Sentinel && mode != SentinelMode.Patrol)
            || patrolIndex < 0 || patrolIndex >= Math.Max(1, PatrolRoute.Count)
            || (Type != EnemyType.Wraith && skipNextEligibleTurn))
        {
            throw new ArgumentException("The behaviour state does not match the enemy type or patrol route.");
        }

        Mode = mode;
        PatrolIndex = patrolIndex;
        SkipNextEligibleTurn = skipNextEligibleTurn;
    }

    public void Reset()
    {
        StunTurnsRemaining = 0;
        Location = StartingLocation;
        Mode = SentinelMode.Patrol;
        PatrolIndex = 0;
        SkipNextEligibleTurn = false;
    }
}
