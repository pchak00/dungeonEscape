using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class ModelTests
{
    [Fact]
    public void RegisteringAPlayerMovesThemToTheEntranceAndWallsBlockMovement()
    {
        Maze maze = new MazeFactory().CreateMaze(1);
        var player = new Player("Prisoner", maze.Exit, new Inventory());
        maze.AddPlayer(player);
        Assert.True(maze.HasPlayerAt(maze.Entrance));

        var floor = new Coordinate(0, 1);
        maze.MovePlayer(player, floor);
        Assert.Throws<InvalidOperationException>(() => maze.MovePlayer(player, new Coordinate(1, 1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => maze.MovePlayer(player, new Coordinate(0, maze.ColumnCount)));
        Assert.Equal(floor, player.Location);

        maze.RemovePlayer(player);
        Assert.Null(maze.Player);
    }

    [Fact]
    public void RemovingWallsRestoresFloorCellsAndPreservesEntrancesAndExits()
    {
        Maze maze = new MazeFactory().CreateMaze(1);
        Wall wall = maze.Walls[0];
        maze.RemoveWall(wall);
        Assert.Equal(CellType.Floor, maze.GetCellTypeAt(wall.Location));
        Assert.DoesNotContain(wall, maze.Walls);

        maze.RemoveAllWalls();
        Assert.Empty(maze.Walls);
        Assert.Equal(CellType.Entrance, maze.GetCellTypeAt(maze.Entrance));
        Assert.Equal(CellType.Exit, maze.GetCellTypeAt(maze.Exit));
    }

    [Fact]
    public void CollectingKeysIsIdempotentAndRemovingASetUpdatesTheMaze()
    {
        Maze maze = new MazeFactory().CreateMaze(1);
        KeySet set = maze.Sets[0];
        Key first = set.Keys[0];
        Key second = set.Keys[1];

        Assert.True(set.CollectKey(first));
        Assert.False(set.CollectKey(first));
        Assert.Equal(1, set.CollectedCount);
        Assert.False(set.IsComplete);
        Assert.True(set.CollectKey(second));
        Assert.True(set.IsComplete);

        maze.RemoveSet(set);
        Assert.Empty(set.Keys);
        Assert.False(set.IsComplete);
        Assert.DoesNotContain(set, maze.Sets);
        Assert.Empty(maze.KeyMagnetsAt(first.Location));
        Assert.Empty(maze.KeyMagnetsAt(second.Location));
    }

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
        var player = new Player("Prisoner", location, inventory, lives: 1);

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
