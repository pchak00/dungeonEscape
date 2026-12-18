namespace DungeonEscape.Core.Generation;

public enum Difficulty
{
    Easy,
    Normal,
    Hard
}

public static class DungeonDifficulties
{
    private const int ExtraPassagePercentage = 12;

    private static readonly DungeonConfiguration Easy = new(
        11, 11, keyCount: 4, hunterCount: 0, sentinelCount: 1, wraithCount: 0, startingLives: 5,
        requiredKeyPercentage: 50, powerUpCount: 6, sentinelDetectionRadius: 3, ExtraPassagePercentage);

    private static readonly DungeonConfiguration Normal = new(
        21, 21, keyCount: 8, hunterCount: 1, sentinelCount: 1, wraithCount: 1, startingLives: 3,
        requiredKeyPercentage: 70, powerUpCount: 4, sentinelDetectionRadius: 5, ExtraPassagePercentage);

    private static readonly DungeonConfiguration Hard = new(
        31, 31, keyCount: 12, hunterCount: 2, sentinelCount: 1, wraithCount: 2, startingLives: 2,
        requiredKeyPercentage: 100, powerUpCount: 2, sentinelDetectionRadius: 7, ExtraPassagePercentage);

    public static DungeonConfiguration GetConfiguration(Difficulty difficulty) => difficulty switch
    {
        Difficulty.Easy => Easy,
        Difficulty.Normal => Normal,
        Difficulty.Hard => Hard,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty), difficulty, "Unknown difficulty.")
    };
}
