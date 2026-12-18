using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public sealed class MazeFactory
{
    public Maze CreateMaze(int mazeId) => mazeId switch
    {
        1 => CreateWinnipegMaze(),
        2 => CreateManitobaMaze(),
        _ => throw new ArgumentOutOfRangeException(nameof(mazeId), mazeId, "Unknown maze ID.")
    };

    private static Maze CreateWinnipegMaze()
    {
        var maze = new Maze("University of Winnipeg", 6, 8, new(0, 0), new(5, 7));

        Coordinate[] wallLocations =
        [
            new(1, 1), new(1, 2), new(1, 4), new(1, 5), new(1, 6),
            new(3, 1), new(3, 2), new(3, 5),
            new(4, 4)
        ];
        foreach (Coordinate location in wallLocations)
        {
            maze.AddWall(new Wall(location));
        }

        maze.AddItem(new InstantPowerUp(InstantPowerUpType.ExtraLife, new(5, 2)));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.StunGuard, new(0, 4)));
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.GetAssignment, new(2, 6)));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.RemoveWall, new(5, 4)));

        maze.AddGuard(new Guard(new(2, 7)));
        maze.AddGuard(new Guard(new(1, 3)));
        maze.AddGuard(new Guard(new(5, 0)));

        var comp2450 = new AssignmentSet("2450");
        var comp2140 = new AssignmentSet("2140");
        maze.AddSet(comp2450);
        maze.AddSet(comp2140);
        maze.AddAssignment(new Assignment("Phase 2", new(0, 2), comp2450));
        maze.AddAssignment(new Assignment("Phase 3", new(4, 7), comp2450));
        maze.AddAssignment(new Assignment("Assignment 1", new(2, 3), comp2140));
        maze.AddAssignment(new Assignment("Assignment 4", new(5, 1), comp2140));

        return maze;
    }

    private static Maze CreateManitobaMaze()
    {
        var maze = new Maze("University of Manitoba", 9, 12, new(0, 0), new(8, 11));

        Coordinate[] wallLocations =
        [
            new(1, 1), new(1, 2), new(1, 3), new(1, 5),
            new(1, 6), new(1, 7), new(1, 9), new(1, 10),
            new(3, 1), new(3, 3), new(3, 4),
            new(3, 6), new(3, 7), new(3, 9), new(4, 10),
            new(5, 0), new(5, 1), new(5, 2), new(5, 4),
            new(5, 6), new(5, 7), new(5, 8),
            new(7, 1), new(7, 2), new(7, 4), new(7, 5),
            new(7, 6), new(7, 8), new(7, 10)
        ];
        foreach (Coordinate location in wallLocations)
        {
            maze.AddWall(new Wall(location));
        }

        maze.AddGuard(new Guard(new(2, 5)));
        maze.AddGuard(new Guard(new(4, 11)));
        maze.AddGuard(new Guard(new(6, 0)));
        maze.AddGuard(new Guard(new(6, 10)));

        maze.AddItem(new InstantPowerUp(InstantPowerUpType.ExtraLife, new(4, 1)));
        maze.AddItem(new InstantPowerUp(InstantPowerUpType.GetAssignment, new(2, 9)));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.StunGuard, new(0, 5)));
        maze.AddItem(new StoredPowerUp(StoredPowerUpType.RemoveWall, new(6, 4)));

        var comp2450 = new AssignmentSet("COMP 2450");
        var comp2140 = new AssignmentSet("COMP 2140");
        var comp2160 = new AssignmentSet("COMP 2160");
        maze.AddSet(comp2450);
        maze.AddSet(comp2140);
        maze.AddSet(comp2160);
        maze.AddAssignment(new Assignment("Phase 2", new(0, 3), comp2450));
        maze.AddAssignment(new Assignment("Phase 3", new(4, 5), comp2450));
        maze.AddAssignment(new Assignment("Assignment 1", new(2, 2), comp2140));
        maze.AddAssignment(new Assignment("Assignment 2", new(6, 7), comp2140));
        maze.AddAssignment(new Assignment("Assignment 3", new(2, 11), comp2160));
        maze.AddAssignment(new Assignment("Assignment 4", new(8, 3), comp2160));

        return maze;
    }
}
