using UniversityEscape.Core.Logic;
using UniversityEscape.Core.Model;

namespace UniversityEscape.Tests;

public sealed class ModelTests
{
    [Fact]
    public void GuardStunCountsDownAndResetRestoresItsStartingPosition()
    {
        var start = new Coordinate(2, 7);
        var guard = new Guard(start) { Location = new Coordinate(2, 6) };
        guard.Stun(5);
        guard.DecrementStunTurn();
        Assert.Equal(4, guard.StunTurnsRemaining);

        guard.Reset();
        guard.DecrementStunTurn();
        Assert.Equal(0, guard.StunTurnsRemaining);
        Assert.Equal(start, guard.Location);
    }

    [Fact]
    public void PlayerOwnsAnIndependentInventoryAndLivesCanBeReset()
    {
        var inventory = new Inventory();
        var location = new Coordinate(0, 0);
        var powerUp = new StoredPowerUp(StoredPowerUpType.StunGuard, location);
        inventory.Add(powerUp);
        var player = new Player("Student", location, inventory, lives: 1);

        inventory.Clear();
        player.Inventory.Clear();
        Assert.Same(powerUp, Assert.Single(player.Inventory.PowerUps));
        player.ConsumePowerUp(powerUp);
        Assert.True(player.Inventory.IsEmpty);

        player.DecrementLife();
        Assert.False(player.HasLivesRemaining);
        Assert.Throws<InvalidOperationException>(player.DecrementLife);
        player.ResetLives();
        player.IncrementLife();
        Assert.Equal(4, player.Lives);
    }
}
