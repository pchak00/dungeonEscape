using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Scoring;

namespace DungeonEscape.Tests;

public sealed class RunScoringTests
{
    [Theory]
    [InlineData(0, 0, 0, 0, Difficulty.Easy, 1000)]
    [InlineData(1, 0, 0, 0, Difficulty.Easy, 1100)]
    [InlineData(0, 1, 0, 0, Difficulty.Easy, 1200)]
    [InlineData(0, 0, 1, 0, Difficulty.Easy, 995)]
    [InlineData(0, 0, 0, 1, Difficulty.Easy, 850)]
    [InlineData(0, 0, 1, 0, Difficulty.Normal, 1493)]
    [InlineData(0, 0, 0, 0, Difficulty.Hard, 2000)]
    [InlineData(0, 0, 0, 0, null, 1000)]
    [InlineData(0, 0, 202, 3, Difficulty.Hard, 0)]
    public void CalculatesExpectedScore(int keys, int lives, long turns, int captures, Difficulty? difficulty, long expected)
    {
        Assert.Equal(expected, RunScoring.Calculate(keys, lives, turns, captures, difficulty));
    }
}
