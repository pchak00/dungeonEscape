using System.Text.Json.Serialization;

namespace DungeonEscape.Core.Generation;

public sealed record DungeonConfiguration
{
    // Odd dimensions leave space for room cells, connecting passages, and a perimeter.
    public const int MinimumDimension = 5;
    public const int MaximumDimension = 99;

    public DungeonConfiguration(int rows, int columns, int keyCount, int hunterCount, int sentinelCount,
        int wraithCount, int startingLives, int requiredKeyPercentage, int powerUpCount, int sentinelDetectionRadius,
        int extraPassagePercentage)
    {
        ValidateDimension(rows, nameof(rows));
        ValidateDimension(columns, nameof(columns));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(keyCount);
        ArgumentOutOfRangeException.ThrowIfNegative(hunterCount);
        ArgumentOutOfRangeException.ThrowIfNegative(sentinelCount);
        ArgumentOutOfRangeException.ThrowIfNegative(wraithCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(startingLives);
        ArgumentOutOfRangeException.ThrowIfLessThan(requiredKeyPercentage, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(requiredKeyPercentage, 100);
        ArgumentOutOfRangeException.ThrowIfNegative(powerUpCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(sentinelDetectionRadius);
        ArgumentOutOfRangeException.ThrowIfNegative(extraPassagePercentage);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(extraPassagePercentage, 100);

        int roomCount = (rows / 2) * (columns / 2);
        // The DFS opens one room per node and one passage per tree edge, even with no loops.
        int placementCapacity = 2 * roomCount - 3;
        if ((long)keyCount + hunterCount + sentinelCount + wraithCount + powerUpCount > placementCapacity)
        {
            throw new ArgumentException("There are too many entities for the dungeon dimensions.");
        }

        Rows = rows;
        Columns = columns;
        KeyCount = keyCount;
        HunterCount = hunterCount;
        SentinelCount = sentinelCount;
        WraithCount = wraithCount;
        StartingLives = startingLives;
        RequiredKeyPercentage = requiredKeyPercentage;
        PowerUpCount = powerUpCount;
        SentinelDetectionRadius = sentinelDetectionRadius;
        ExtraPassagePercentage = extraPassagePercentage;
    }

    public int Rows { get; }
    public int Columns { get; }
    public int KeyCount { get; }
    public int HunterCount { get; }
    public int SentinelCount { get; }
    public int WraithCount { get; }
    [JsonIgnore]
    public int EnemyCount => HunterCount + SentinelCount + WraithCount;
    public int StartingLives { get; }
    public int RequiredKeyPercentage { get; }
    [JsonIgnore]
    public int RequiredKeys => (KeyCount * RequiredKeyPercentage + 99) / 100;
    public int PowerUpCount { get; }
    public int SentinelDetectionRadius { get; }
    public int ExtraPassagePercentage { get; }

    private static void ValidateDimension(int dimension, string parameterName)
    {
        if (dimension < MinimumDimension || dimension > MaximumDimension || dimension % 2 == 0)
        {
            throw new ArgumentOutOfRangeException(parameterName, dimension,
                $"Dungeon dimensions must be odd numbers from {MinimumDimension} to {MaximumDimension}.");
        }
    }
}
