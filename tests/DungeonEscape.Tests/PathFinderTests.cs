using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class PathFinderTests
{
    [Fact]
    public void ShortestPathTakesADirectStepWhenThePlayerIsAdjacent()
    {
        var maze = new Maze("Test", 2, 3, new(0, 0), new(1, 2));
        var pathFinder = new PathFinder();
        var start = new Coordinate(1, 1);
        var destination = new Coordinate(1, 0);
        Coordinate[] expected = [start, destination];

        Assert.Equal(expected, pathFinder.FindPath(maze, start, destination));
        Assert.Equal(expected[1], pathFinder.FindNextStep(maze, start, destination));
        Assert.Equal([start], pathFinder.FindPath(maze, start, start));
        Assert.Null(pathFinder.FindNextStep(maze, start, start));
    }

    [Fact]
    public void GuardTakesTheShortestDetourAndUsesTheShortcutAfterAWallIsRemoved()
    {
        var maze = new Maze("Test", 3, 5, new(1, 0), new(2, 4));
        maze.AddPlayer(new Player("Prisoner", maze.Entrance, new Inventory()));
        var wall = new Wall(new(1, 2));
        maze.AddWall(wall);
        var start = new Coordinate(1, 3);
        var guard = new Guard(start);
        maze.AddGuard(guard);
        var pathFinder = new PathFinder();
        var controller = new GuardController(pathFinder);

        Coordinate[] expected = [start, new(2, 3), new(2, 2), new(2, 1), new(2, 0), maze.Entrance];
        Assert.Equal(expected, pathFinder.FindPath(maze, start, maze.Entrance));
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, guard));
        Assert.Equal(expected[1], guard.Location);

        guard.Reset();
        maze.RemoveWall(wall);
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, guard));
        Assert.Equal(wall.Location, guard.Location);
    }

    [Fact]
    public void GuardFallsBackToALegalNeighborOrStaysIfTrapped()
    {
        var maze = new Maze("Test", 3, 3, new(0, 0), new(2, 0));
        maze.AddPlayer(new Player("Prisoner", maze.Entrance, new Inventory()));
        for (int row = 0; row < maze.RowCount; row++)
        {
            maze.AddWall(new Wall(new(row, 1)));
        }

        var pathFinder = new PathFinder();
        var controller = new GuardController(pathFinder);
        var guard = new Guard(new(0, 2));
        maze.AddGuard(guard);
        Assert.False(pathFinder.HasPath(maze, guard.Location, maze.Entrance));
        Assert.Equal(GuardTurnResult.Moved, controller.TakeTurn(maze, guard));
        Assert.Equal(new Coordinate(1, 2), guard.Location);

        guard.Reset();
        maze.AddWall(new Wall(new(1, 2)));
        Assert.Equal(GuardTurnResult.Stayed, controller.TakeTurn(maze, guard));
        Assert.Equal(guard.StartingLocation, guard.Location);
    }

    [Fact]
    public void MazeValidationChecksObjectsEvenWhenTheExitIsReachable()
    {
        var maze = new Maze("Test", 3, 3, new(0, 0), new(2, 0));
        var engine = new GameEngine(new Player("Prisoner", maze.Entrance, new Inventory()));
        var wall = new Wall(new(2, 1));
        maze.AddWall(new Wall(new(0, 1)));
        maze.AddWall(new Wall(new(1, 1)));
        maze.AddWall(wall);
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.ExtraLife, new(0, 2)));

        Assert.False(engine.IsMazeValid(maze, maze.Entrance));
        maze.RemoveWall(wall);
        Assert.True(engine.IsMazeValid(maze, maze.Entrance));
    }
}
