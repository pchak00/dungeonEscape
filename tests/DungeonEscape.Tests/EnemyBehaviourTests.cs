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

    private static Maze CreateMaze()
    {
        var maze = new Maze("Test", 7, 7, new(0, 0), new(6, 6));
        maze.AddPlayer(new Player("Tester", maze.Entrance, new Inventory()));
        return maze;
    }
}
