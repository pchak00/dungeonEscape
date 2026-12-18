namespace UniversityEscape.Core.Logic;

public enum TurnOutcome
{
    Success,
    InvalidAction,
    Captured,
    MazeEscaped
}

public enum TurnError
{
    OutOfBounds,
    BlockedByWall,
    PowerUpUnavailable,
    InvalidGuardNumber,
    WallNotFound
}

public enum GameEventType
{
    PlayerMoved,
    AssignmentCollected,
    PowerUpCollected,
    PowerUpUsed,
    SetCompleted,
    RewardGranted,
    PlayerCaptured,
    MazeRestarted,
    MazeCompleted
}

public sealed record GameEvent(GameEventType Type, string Data = "");

public sealed class TurnResult
{
    internal TurnResult(TurnOutcome outcome, List<GameEvent> events)
    {
        Outcome = outcome;
        Events = Array.AsReadOnly(events.ToArray());
    }

    internal TurnResult(TurnError error)
    {
        Outcome = TurnOutcome.InvalidAction;
        Error = error;
        Events = [];
    }

    public TurnOutcome Outcome { get; }
    public TurnError? Error { get; }
    public bool TurnConsumed => Outcome != TurnOutcome.InvalidAction;
    public IReadOnlyList<GameEvent> Events { get; }
}
