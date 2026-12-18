namespace DungeonEscape.Api.Services;

internal sealed class GameSessionOptions
{
    public int MaximumSessions { get; init; } = 128;
    public TimeSpan IdleTimeout { get; init; } = TimeSpan.FromMinutes(30);
    public TimeSpan DurableRetention { get; init; } = TimeSpan.FromDays(7);
    public TimeSpan SweepInterval { get; init; } = TimeSpan.FromMinutes(1);
}
