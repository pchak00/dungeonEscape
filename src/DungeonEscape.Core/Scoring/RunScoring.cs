using DungeonEscape.Core.Generation;

namespace DungeonEscape.Core.Scoring;

/// <summary>Calculates the score for a successfully escaped dungeon.</summary>
public static class RunScoring
{
    public const int Version = 1;
    private const int EscapeBonus = 1000;
    private const int PointsPerKey = 100;
    private const int PointsPerLife = 200;
    private const int TurnPenalty = 5;
    private const int CapturePenalty = 150;

    public static long Calculate(int collectedKeys, int remainingLives, long turns, int captures, Difficulty? difficulty)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(collectedKeys);
        ArgumentOutOfRangeException.ThrowIfNegative(remainingLives);
        ArgumentOutOfRangeException.ThrowIfNegative(turns);
        ArgumentOutOfRangeException.ThrowIfNegative(captures);

        decimal multiplier = difficulty switch
        {
            null or Difficulty.Easy => 1m,
            Difficulty.Normal => 1.5m,
            Difficulty.Hard => 2m,
            _ => throw new ArgumentOutOfRangeException(nameof(difficulty))
        };
        decimal baseScore = EscapeBonus + collectedKeys * (decimal)PointsPerKey + remainingLives * (decimal)PointsPerLife
            - turns * (decimal)TurnPenalty - captures * (decimal)CapturePenalty;
        return (long)Math.Round(Math.Max(0m, baseScore) * multiplier, MidpointRounding.AwayFromZero);
    }
}
