using UniversityEscape.Core.Logic;
using UniversityEscape.Core.Model;

namespace UniversityEscape.Tests;

public sealed class GameEngineTests
{
    [Fact]
    public void InvalidActionsPreservePositionInventoryWallsAndGuardTurns()
    {
        GameEngine engine = StartGame();
        Maze maze = engine.ActiveMaze;
        Guard guard = maze.Guards[0];
        guard.Stun(10);
        Coordinate guardStart = guard.Location;
        var wall = new Coordinate(1, 1);

        AssertRejected(TurnError.OutOfBounds, engine.MovePlayer(Direction.Up));
        Assert.Equal(maze.Entrance, engine.Player.Location);
        AssertRejected(TurnError.PowerUpUnavailable, engine.UseRemoveWallPowerUp(wall));
        AssertRejected(TurnError.PowerUpUnavailable, engine.UseStunPowerUp(1));

        var stun = new StoredPowerUp(StoredPowerUpType.StunGuard, maze.Entrance);
        var removeWall = new StoredPowerUp(StoredPowerUpType.RemoveWall, maze.Entrance);
        engine.Player.CollectPowerUp(stun);
        engine.Player.CollectPowerUp(removeWall);
        maze.MovePlayer(engine.Player, new Coordinate(0, 1));

        AssertRejected(TurnError.BlockedByWall, engine.MovePlayer(Direction.Down));
        AssertRejected(TurnError.InvalidGuardNumber, engine.UseStunPowerUp(0));
        AssertRejected(TurnError.InvalidGuardNumber, engine.UseStunPowerUp(maze.Guards.Count + 1));
        AssertRejected(TurnError.WallNotFound, engine.UseRemoveWallPowerUp(maze.Entrance));
        AssertRejected(TurnError.WallNotFound, engine.UseRemoveWallPowerUp(new Coordinate(maze.RowCount, 0)));
        Assert.Equal(new Coordinate(0, 1), engine.Player.Location);
        Assert.Equal(guardStart, guard.Location);
        Assert.Equal(10, guard.StunTurnsRemaining);
        Assert.Equal(new[] { stun, removeWall }, engine.Player.Inventory.PowerUps);
        Assert.True(maze.IsWall(wall));
    }

    [Fact]
    public void StunUseConsumesATurnAndTheTargetSkipsFiveGuardTurns()
    {
        GameEngine engine = StartGame();
        Maze maze = engine.ActiveMaze;
        Guard target = maze.Guards[0];
        Guard other = maze.Guards[1];
        other.Stun(20);
        maze.Guards[2].Stun(20);
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, maze.Entrance));

        TurnResult result = engine.UseStunPowerUp(1);
        Assert.Equal(TurnOutcome.Success, result.Outcome);
        Assert.Equal(new GameEvent(GameEventType.PowerUpUsed, "StunGuard"), Assert.Single(result.Events));
        Assert.True(engine.Player.Inventory.IsEmpty);
        Assert.Equal(4, target.StunTurnsRemaining);
        Assert.Equal(19, other.StunTurnsRemaining);

        engine.MovePlayer(Direction.Right);
        engine.MovePlayer(Direction.Left);
        engine.MovePlayer(Direction.Right);
        engine.MovePlayer(Direction.Left);
        Assert.False(target.IsStunned);
        Assert.Equal(target.StartingLocation, target.Location);

        engine.MovePlayer(Direction.Right);
        Assert.NotEqual(target.StartingLocation, target.Location);
    }

    [Fact]
    public void WallRemovalConsumesOneItemAndAdvancesGuardTurns()
    {
        GameEngine engine = StartGameWithStunnedGuards();
        Maze maze = engine.ActiveMaze;
        var wall = new Coordinate(1, 1);
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.RemoveWall, maze.Entrance));
        var second = new StoredPowerUp(StoredPowerUpType.RemoveWall, maze.Entrance);
        engine.Player.CollectPowerUp(second);

        TurnResult result = engine.UseRemoveWallPowerUp(wall);
        Assert.True(result.TurnConsumed);
        Assert.Equal(new GameEvent(GameEventType.PowerUpUsed, "RemoveWall"), Assert.Single(result.Events));
        Assert.Equal(CellType.Floor, maze.GetCellTypeAt(wall));
        Assert.Same(second, Assert.Single(engine.Player.Inventory.PowerUps));
        Assert.Equal(19, maze.Guards[0].StunTurnsRemaining);
    }

    [Fact]
    public void PickupsAndSetRewardsResolveInOrderAndRewardOnlyOnce()
    {
        GameEngine engine = StartGameWithStunnedGuards();
        Maze maze = engine.ActiveMaze;
        var destination = new Coordinate(0, 2);
        AssignmentSet set = maze.Sets[0];
        set.CollectAssignment(set.Assignments[1]);
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.ExtraLife, destination));
        var stored = new StoredPowerUp(StoredPowerUpType.StunGuard, destination);
        maze.AddItem(stored);
        maze.MovePlayer(engine.Player, new Coordinate(0, 1));

        TurnResult result = engine.MovePlayer(Direction.Right);

        Assert.Equal(
            [GameEventType.PlayerMoved, GameEventType.AssignmentCollected, GameEventType.PowerUpUsed,
                GameEventType.PowerUpCollected, GameEventType.SetCompleted, GameEventType.RewardGranted],
            result.Events.Select(gameEvent => gameEvent.Type));
        Assert.Equal(4, engine.Player.Lives);
        Assert.Empty(maze.GetItemsAt(destination));
        Assert.True(set.IsRewardClaimed);
        Assert.Equal(2, engine.Player.Inventory.PowerUps.Count);
        Assert.Same(stored, engine.Player.Inventory.PowerUps[0]);

        engine.MovePlayer(Direction.Left);
        Assert.Single(engine.MovePlayer(Direction.Right).Events);
        Assert.Equal(2, engine.Player.Inventory.PowerUps.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void InstantAssignmentPowerOnlyCollectsAnUnfoundAssignment(bool allFound)
    {
        GameEngine engine = StartGameWithStunnedGuards();
        Maze maze = engine.ActiveMaze;
        Assignment last = maze.Assignments[^1];
        foreach (Assignment assignment in maze.Assignments)
        {
            if (allFound || assignment != last)
            {
                assignment.Set.CollectAssignment(assignment);
            }
        }

        maze.MovePlayer(engine.Player, new Coordinate(2, 5));
        TurnResult result = engine.MovePlayer(Direction.Right);

        Assert.Equal(engine.TotalAssignments, engine.CollectedAssignments);
        Assert.Empty(maze.GetItemsAt(new Coordinate(2, 6)));
        Assert.Contains(new GameEvent(GameEventType.PowerUpUsed, "GetAssignment"), result.Events);
        Assert.Equal(allFound ? 0 : 1, result.Events.Count(gameEvent => gameEvent.Type == GameEventType.AssignmentCollected));
        if (!allFound)
        {
            Assert.Contains(new GameEvent(GameEventType.AssignmentCollected, last.Name), result.Events);
        }
    }

    private static GameEngine StartGame(int mazeId = 1, int lives = Player.DefaultLives)
    {
        var engine = new GameEngine(new Player("Student", new Coordinate(0, 0), new Inventory(), lives));
        engine.StartMaze(mazeId);
        return engine;
    }

    private static GameEngine StartGameWithStunnedGuards(int lives = Player.DefaultLives)
    {
        GameEngine engine = StartGame(lives: lives);
        foreach (Guard guard in engine.ActiveMaze.Guards)
        {
            guard.Stun(20);
        }

        return engine;
    }

    private static void AssertRejected(TurnError expected, TurnResult result)
    {
        Assert.False(result.TurnConsumed);
        Assert.Equal(TurnOutcome.InvalidAction, result.Outcome);
        Assert.Equal(expected, result.Error);
        Assert.Empty(result.Events);
    }

    private static string Format(Coordinate cell) => $"{cell.Row},{cell.Column}";
}
