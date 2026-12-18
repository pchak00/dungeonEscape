namespace UniversityEscape.Core.Model;

public sealed class Guard(Coordinate startingLocation) : IMazeObject
{
    public Coordinate StartingLocation { get; } = startingLocation;
    public Coordinate Location { get; set; } = startingLocation;
    public int StunTurnsRemaining { get; private set; }
    public bool IsStunned => StunTurnsRemaining > 0;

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

    public void Reset()
    {
        StunTurnsRemaining = 0;
        Location = StartingLocation;
    }
}
