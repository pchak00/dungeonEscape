using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Tests;

public sealed class EnemyBehaviourTests
{
    private readonly GuardController controller = new(new PathFinder(), new Random(371));

    [Fact]
    public void HunterPursuesThePlayersCurrentLocation()
    {
        Maze maze = CreateMaze();
        var hunter = new Guard(new(3, 3));
        maze.AddGuard(hunter);
        maze.MovePlayer(maze.Player!, new(3, 6));

        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, hunter));
        Assert.Equal(new Coordinate(3, 4), hunter.Location);
        maze.MovePlayer(maze.Player!, new(0, 4));
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, hunter));
        Assert.Equal(new Coordinate(2, 4), hunter.Location);
    }

    [Fact]
    public void SentinelResumesItsPatrolWaypointWhenSightIsLost()
    {
        Maze maze = CreateMaze();
        var start = new Coordinate(3, 2);
        var waypoint = new Coordinate(3, 4);
        var sentinel = new Guard(start, EnemyType.Sentinel, [start, waypoint], detectionRadius: 3);
        maze.AddGuard(sentinel);

        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(new Coordinate(3, 3), sentinel.Location);
        Assert.Equal(SentinelMode.Patrol, sentinel.Mode);
        Assert.Equal(1, sentinel.PatrolIndex);

        maze.MovePlayer(maze.Player!, new(1, 3));
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(new Coordinate(2, 3), sentinel.Location);
        Assert.Equal(SentinelMode.Pursuit, sentinel.Mode);
        Assert.Equal(1, sentinel.PatrolIndex);

        maze.MovePlayer(maze.Player!, new(0, 0));
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(new Coordinate(3, 3), sentinel.Location);
        Assert.Equal(SentinelMode.Patrol, sentinel.Mode);
        Assert.Equal(1, sentinel.PatrolIndex);
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(waypoint, sentinel.Location);
    }

    [Theory]
    [InlineData(3, 5, 3, 4)]
    [InlineData(4, 4, 4, 3)]
    public void SentinelRequiresClearSightEvenWithinItsRadius(int playerRow, int playerColumn, int wallRow, int wallColumn)
    {
        Maze maze = CreateMaze();
        var start = new Coordinate(3, 3);
        var sentinel = new Guard(start, EnemyType.Sentinel, [start, new(3, 2)], detectionRadius: 3);
        maze.AddGuard(sentinel);
        var wall = new Wall(new(wallRow, wallColumn));
        maze.AddWall(wall);
        maze.MovePlayer(maze.Player!, new(playerRow, playerColumn));

        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(SentinelMode.Patrol, sentinel.Mode);
        maze.RemoveWall(wall);
        sentinel.Reset();
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, sentinel));
        Assert.Equal(SentinelMode.Pursuit, sentinel.Mode);
    }

    [Fact]
    public void WraithMovesOnAlternatingEligibleTurns()
    {
        Maze maze = CreateMaze();
        var wraith = new Guard(new(3, 0), EnemyType.Wraith);
        maze.AddGuard(wraith);
        maze.MovePlayer(maze.Player!, new(3, 6));

        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, wraith));
        wraith.Stun(2);
        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, wraith));
        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, wraith));
        Assert.True(wraith.SkipNextEligibleTurn);
        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, wraith));
        Assert.Equal(new Coordinate(3, 1), wraith.Location);
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, wraith));
        Assert.Equal(new Coordinate(3, 2), wraith.Location);
    }

    [Theory]
    [InlineData(EnemyType.Hunter)]
    [InlineData(EnemyType.Sentinel)]
    [InlineData(EnemyType.Wraith)]
    public void StunPreventsMovementAndPreservesBehaviourState(EnemyType type)
    {
        Maze maze = CreateMaze();
        var start = new Coordinate(3, 3);
        Guard guard = type == EnemyType.Sentinel ? new Guard(start, type, [start, new(3, 4)], 5) : new Guard(start, type);
        maze.AddGuard(guard);
        maze.MovePlayer(maze.Player!, new(3, 5));
        guard.Stun(1);

        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, guard));
        Assert.Equal(start, guard.Location);
        Assert.False(guard.IsStunned);
        Assert.False(guard.SkipNextEligibleTurn);
        Assert.Equal(SentinelMode.Patrol, guard.Mode);
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, guard));
    }

    [Fact]
    public void WraithAndSentinelStayWhenTheirTargetsAreUnreachable()
    {
        Maze maze = CreateMaze();
        for (int row = 0; row < maze.RowCount; row++)
        {
            maze.AddWall(new Wall(new(row, 3)));
        }

        var sentinel = new Guard(new(4, 4), EnemyType.Sentinel, [new(4, 4), new(1, 1)], detectionRadius: 6);
        var wraith = new Guard(new(5, 4), EnemyType.Wraith);
        maze.AddGuard(sentinel);
        maze.AddGuard(wraith);

        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, sentinel));
        Assert.Equal(SentinelMode.Patrol, sentinel.Mode);
        Assert.Equal(1, sentinel.PatrolIndex);
        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, wraith));
        Assert.True(wraith.SkipNextEligibleTurn);
    }

    [Fact]
    public void CaptureResetsEnemyStateWhileKeepingPlayerProgress()
    {
        var engine = new GameEngine(new Player("Tester", new(0, 0), new Inventory()));
        engine.StartProceduralDungeon(DungeonDifficulties.GetConfiguration(Difficulty.Normal), 317);
        Maze maze = engine.ActiveMaze;
        Guard sentinel = Assert.Single(maze.Guards, guard => guard.Type == EnemyType.Sentinel);
        Guard hunter = Assert.Single(maze.Guards, guard => guard.Type == EnemyType.Hunter);
        Guard wraith = Assert.Single(maze.Guards, guard => guard.Type == EnemyType.Wraith);
        maze.MovePlayer(engine.Player, sentinel.Location);
        controller.TakeTurn(maze, sentinel);
        Assert.Equal(SentinelMode.Pursuit, sentinel.Mode);
        controller.TakeTurn(maze, wraith);
        Assert.True(wraith.SkipNextEligibleTurn);
        sentinel.Stun(5);
        maze.Keys[0].Set.CollectKey(maze.Keys[0]);

        hunter.Location = maze.Entrance;
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, maze.Entrance));
        maze.MovePlayer(engine.Player, maze.Entrance);
        Assert.Equal(TurnOutcome.Captured, engine.UseStunPowerUp(1).Outcome);

        Assert.Same(maze, engine.ActiveMaze);
        Assert.Equal(2, engine.Player.Lives);
        Assert.Equal(1, engine.CollectedKeys);
        Assert.All(maze.Guards, guard =>
        {
            Assert.Equal(guard.StartingLocation, guard.Location);
            Assert.Equal(SentinelMode.Patrol, guard.Mode);
            Assert.Equal(0, guard.PatrolIndex);
            Assert.False(guard.SkipNextEligibleTurn);
            Assert.False(guard.IsStunned);
        });
    }

    [Fact]
    public void SaveRestoresSentinelPursuitAndWraithCadenceAndRestartResetsThem()
    {
        DirectoryInfo directory = Directory.CreateTempSubdirectory("dungeon-enemy-tests-");
        try
        {
            var persistence = new JsonGamePersistence(Path.Combine(directory.FullName, "game.json"));
            var engine = new GameEngine(new Player("Tester", new(0, 0), new Inventory()), persistence);
            engine.StartProceduralDungeon(DungeonDifficulties.GetConfiguration(Difficulty.Normal), 317);
            Maze maze = engine.ActiveMaze;
            Guard sentinel = Assert.Single(maze.Guards, guard => guard.Type == EnemyType.Sentinel);
            Guard wraith = Assert.Single(maze.Guards, guard => guard.Type == EnemyType.Wraith);
            controller.TakeTurn(maze, sentinel);
            Assert.Equal(1, sentinel.PatrolIndex);
            maze.MovePlayer(engine.Player, sentinel.Location);
            controller.TakeTurn(maze, sentinel);
            sentinel.Stun(3);
            controller.TakeTurn(maze, wraith);
            maze.MovePlayer(engine.Player, maze.Entrance);
            persistence.SaveGame(new GameState(maze, engine.Generation!, engine.Status));

            GameEngine resumed = Assert.IsType<GameEngine>(GameEngine.ResumeGame(persistence));
            Maze restored = resumed.ActiveMaze;
            Guard restoredSentinel = Assert.Single(restored.Guards, guard => guard.Type == EnemyType.Sentinel);
            Guard restoredWraith = Assert.Single(restored.Guards, guard => guard.Type == EnemyType.Wraith);
            Assert.Equal(sentinel.Location, restoredSentinel.Location);
            Assert.Equal(sentinel.PatrolRoute, restoredSentinel.PatrolRoute);
            Assert.Equal(sentinel.DetectionRadius, restoredSentinel.DetectionRadius);
            Assert.Equal(1, restoredSentinel.PatrolIndex);
            Assert.Equal(3, restoredSentinel.StunTurnsRemaining);
            Assert.Equal(SentinelMode.Pursuit, restoredSentinel.Mode);
            Assert.Equal(wraith.Location, restoredWraith.Location);
            Assert.True(restoredWraith.SkipNextEligibleTurn);
            Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(restored, restoredWraith));
            Assert.False(restoredWraith.SkipNextEligibleTurn);
            Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(restored, restoredWraith));
            Assert.True(restoredWraith.SkipNextEligibleTurn);

            resumed.Player.DecrementLife();
            resumed.Player.DecrementLife();
            restored.Guards[0].Location = restored.Entrance;
            resumed.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, restored.Entrance));
            Assert.Equal(TurnOutcome.Captured, resumed.UseStunPowerUp(1).Outcome);
            Assert.NotSame(restored, resumed.ActiveMaze);
            Assert.All(resumed.ActiveMaze.Guards, guard =>
            {
                Assert.Equal(guard.StartingLocation, guard.Location);
                Assert.Equal(SentinelMode.Patrol, guard.Mode);
                Assert.Equal(0, guard.PatrolIndex);
                Assert.False(guard.SkipNextEligibleTurn);
                Assert.False(guard.IsStunned);
            });
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    private static Maze CreateMaze()
    {
        var maze = new Maze("Test", 7, 7, new(0, 0), new(6, 6));
        maze.AddPlayer(new Player("Tester", maze.Entrance, new Inventory()));
        return maze;
    }
}
