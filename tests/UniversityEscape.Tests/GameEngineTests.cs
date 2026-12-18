using UniversityEscape.Core.Logic;
using UniversityEscape.Core.Model;

namespace UniversityEscape.Tests;

public sealed class GameEngineTests
{
    [Theory]
    [InlineData(1, """
        0,1 lives=3 assignments=0 guards=[1,7 0,3 4,0] events=[PlayerMoved]
        0,2 lives=3 assignments=1 guards=[0,7 0,4 3,0] events=[PlayerMoved AssignmentCollected]
        0,3 lives=3 assignments=1 guards=[1,7 0,5 2,0] events=[PlayerMoved]
        0,4 lives=3 assignments=1 guards=[0,7 0,6 1,0] events=[PlayerMoved PowerUpCollected]
        """)]
    [InlineData(2, """
        0,1 lives=3 assignments=0 guards=[2,6 3,11 6,1 5,10] events=[PlayerMoved]
        0,2 lives=3 assignments=0 guards=[2,7 2,11 6,2 5,11] events=[PlayerMoved]
        0,3 lives=3 assignments=1 guards=[2,8 1,11 6,3 4,11] events=[PlayerMoved AssignmentCollected]
        0,4 lives=3 assignments=1 guards=[1,8 0,11 5,3 3,11] events=[PlayerMoved]
        """)]
    public void OpeningTurnsMatchTheJavaGame(int mazeId, string expected)
    {
        GameEngine engine = StartGame(mazeId);
        // Starting with the untouched Java layouts, move right four times in each maze.
        foreach (string line in expected.ReplaceLineEndings("\n").Split('\n'))
        {
            TurnResult result = engine.MovePlayer(Direction.Right);
            Assert.True(result.TurnConsumed);
            Assert.Equal(TurnOutcome.Success, result.Outcome);

            string guards = string.Join(' ', engine.ActiveMaze.Guards.Select(guard => Format(guard.Location)));
            string events = string.Join(' ', result.Events.Select(gameEvent => gameEvent.Type));
            Assert.Equal(
                line,
                $"{Format(engine.Player.Location)} lives={engine.Player.Lives} assignments={engine.CollectedAssignments} "
                    + $"guards=[{guards}] events=[{events}]");
        }
    }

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

    [Fact]
    public void CaptureByAGuardPreservesProgressAndStopsTheOtherGuards()
    {
        GameEngine engine = StartGameWithStunnedGuards();
        Maze maze = engine.ActiveMaze;
        var wall = new Coordinate(1, 1);
        maze.RemoveWall(maze.GetWallAt(wall));
        var powerUp = new StoredPowerUp(StoredPowerUpType.StunGuard, maze.Entrance);
        engine.Player.CollectPowerUp(powerUp);
        Guard first = maze.Guards[0];
        first.Location = new Coordinate(0, 1);
        first.Stun(0);
        maze.MovePlayer(engine.Player, new Coordinate(0, 3));

        TurnResult result = engine.MovePlayer(Direction.Left);

        Assert.Equal(TurnOutcome.Captured, result.Outcome);
        Assert.Equal(
            [GameEventType.PlayerMoved, GameEventType.AssignmentCollected, GameEventType.PlayerCaptured],
            result.Events.Select(gameEvent => gameEvent.Type));
        Assert.Same(maze, engine.ActiveMaze);
        Assert.Equal(2, engine.Player.Lives);
        Assert.Equal(maze.Entrance, engine.Player.Location);
        Assert.Equal(1, engine.CollectedAssignments);
        Assert.Same(powerUp, Assert.Single(engine.Player.Inventory.PowerUps));
        Assert.False(maze.IsWall(wall));
        Assert.All(maze.Guards, guard =>
        {
            Assert.Equal(guard.StartingLocation, guard.Location);
            Assert.False(guard.IsStunned);
        });
    }

    [Fact]
    public void CaptureOnTheLastLifeRestoresTheOriginalMaze()
    {
        GameEngine engine = StartGameWithStunnedGuards(lives: 1);
        Maze original = engine.ActiveMaze;
        Wall wall = original.Walls[0];
        original.RemoveWall(wall);
        original.Assignments[0].Set.CollectAssignment(original.Assignments[0]);
        original.RemoveItem(original.Items[0]);
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, original.Entrance));
        original.Guards[0].Location = new Coordinate(0, 1);

        TurnResult result = engine.MovePlayer(Direction.Right);

        Assert.Equal(TurnOutcome.Captured, result.Outcome);
        Assert.Equal(
            [GameEventType.PlayerMoved, GameEventType.PlayerCaptured, GameEventType.MazeRestarted],
            result.Events.Select(gameEvent => gameEvent.Type));
        Assert.Equal(GameStatus.Playing, engine.Status);
        Assert.Equal(1, engine.ActiveMazeId);
        Assert.NotSame(original, engine.ActiveMaze);
        Assert.Null(original.Player);
        Assert.Same(engine.Player, engine.ActiveMaze.Player);
        Assert.Equal(engine.ActiveMaze.Entrance, engine.Player.Location);
        Assert.Equal(Player.DefaultLives, engine.Player.Lives);
        Assert.True(engine.Player.Inventory.IsEmpty);
        Assert.Equal(0, engine.CollectedAssignments);
        Assert.True(engine.ActiveMaze.IsWall(wall.Location));
        Assert.Equal(original.Items.Count + 1, engine.ActiveMaze.Items.Count);
    }

    [Fact]
    public void EscapeRequiresHalfTheAssignmentsAndKeepsLivesAndInventoryInTheNextMaze()
    {
        GameEngine engine = StartGameWithStunnedGuards(lives: 2);
        Maze maze = engine.ActiveMaze;
        var nextToExit = new Coordinate(5, 6);
        maze.MovePlayer(engine.Player, nextToExit);
        Assert.Equal(TurnOutcome.Success, engine.MovePlayer(Direction.Right).Outcome);
        Assert.Equal(GameStatus.Playing, engine.Status);
        Assert.Throws<InvalidOperationException>(() => engine.StartMaze(2));

        var carried = new StoredPowerUp(StoredPowerUpType.RemoveWall, maze.Entrance);
        engine.Player.CollectPowerUp(carried);
        maze.Assignments[0].Set.CollectAssignment(maze.Assignments[0]);
        maze.Assignments[2].Set.CollectAssignment(maze.Assignments[2]);
        maze.MovePlayer(engine.Player, nextToExit);
        int stunTurns = maze.Guards[0].StunTurnsRemaining;

        TurnResult result = engine.MovePlayer(Direction.Right);
        Assert.Equal(TurnOutcome.MazeEscaped, result.Outcome);
        Assert.Contains(new GameEvent(GameEventType.MazeCompleted), result.Events);
        Assert.Equal(GameStatus.MazeCompleted, engine.Status);
        Assert.Equal(stunTurns, maze.Guards[0].StunTurnsRemaining);
        Assert.Throws<InvalidOperationException>(() => engine.MovePlayer(Direction.Left));

        engine.StartMaze(2);
        Assert.Null(maze.Player);
        Assert.Equal(2, engine.ActiveMazeId);
        Assert.Equal(GameStatus.Playing, engine.Status);
        Assert.Equal(2, engine.Player.Lives);
        Assert.Same(carried, Assert.Single(engine.Player.Inventory.PowerUps));
        Assert.Equal(engine.ActiveMaze.Entrance, engine.Player.Location);
        Assert.Equal(0, engine.CollectedAssignments);
    }

    [Fact]
    public void GuardOnTheExitCapturesBeforeVictoryEvenWhenStunned()
    {
        GameEngine engine = StartGameWithStunnedGuards();
        Maze maze = engine.ActiveMaze;
        maze.Assignments[0].Set.CollectAssignment(maze.Assignments[0]);
        maze.Assignments[2].Set.CollectAssignment(maze.Assignments[2]);
        maze.Guards[0].Location = maze.Exit;
        maze.MovePlayer(engine.Player, new Coordinate(5, 6));

        TurnResult result = engine.MovePlayer(Direction.Right);

        Assert.Equal(TurnOutcome.Captured, result.Outcome);
        Assert.Equal(GameStatus.Playing, engine.Status);
        Assert.DoesNotContain(new GameEvent(GameEventType.MazeCompleted), result.Events);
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
