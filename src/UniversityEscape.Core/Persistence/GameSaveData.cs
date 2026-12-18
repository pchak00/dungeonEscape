using System.Text.Json;
using UniversityEscape.Core.Logic;
using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Persistence;

// The JSON member names follow the Java save format, including its row-first xAxis convention.
internal sealed record GameSaveData(int MazeId, GameStatus Status, GameSaveData.MazeData Maze)
{
    internal static GameSaveData FromState(GameState state)
    {
        Maze maze = state.Maze;
        Player player = maze.Player ?? throw new InvalidOperationException("The maze has no player to save.");
        var playerData = new PlayerData(
            player.Name, player.Lives, CoordinateData.From(player.Location),
            player.Inventory.PowerUps.Select(ToStoredPowerUp).ToArray());

        var setIds = new Dictionary<AssignmentSet, int>();
        var sets = new List<SetData>();
        foreach (AssignmentSet set in maze.Sets)
        {
            int id = sets.Count + 1;
            setIds.Add(set, id);
            sets.Add(new SetData(id, set.Name, set.IsRewardClaimed));
        }

        IReadOnlyList<IItem> items = maze.Items;
        var mazeData = new MazeData(
            maze.Name, maze.RowCount, maze.ColumnCount,
            CoordinateData.From(maze.Entrance), CoordinateData.From(maze.Exit), playerData,
            maze.Walls.Select(wall => new WallData(CoordinateData.From(wall.Location))).ToArray(),
            maze.Guards.Select(guard => new GuardData(
                CoordinateData.From(guard.StartingLocation), CoordinateData.From(guard.Location), guard.StunTurnsRemaining)).ToArray(),
            sets.ToArray(),
            maze.Assignments.Select(assignment => new AssignmentData(
                assignment.Name, assignment.IsFound, CoordinateData.From(assignment.Location), setIds[assignment.Set])).ToArray(),
            items.OfType<StoredPowerUp>().Select(ToStoredPowerUp).ToArray(),
            items.OfType<InstantPowerUp>().Select(item => new InstantPowerUpData(item.Type, CoordinateData.From(item.Location))).ToArray());
        return new GameSaveData(state.MazeId, state.Status, mazeData);
    }

    internal GameState ToState()
    {
        var maze = new Maze(Maze.Name, Maze.RowSize, Maze.ColumnSize, Maze.Entrance.ToCoordinate(), Maze.Exit.ToCoordinate());
        foreach (WallData wall in SavedEntries(Maze.Walls))
        {
            maze.AddWall(new Wall(wall.Location.ToCoordinate()));
        }

        var setsById = new Dictionary<int, AssignmentSet>();
        foreach (SetData savedSet in SavedEntries(Maze.AssignmentSets))
        {
            var set = new AssignmentSet(savedSet.Name);
            if (savedSet.Id <= 0 || !setsById.TryAdd(savedSet.Id, set))
            {
                throw new JsonException("Assignment sets must have unique positive IDs.");
            }

            if (savedSet.RewardClaimed)
            {
                set.MarkRewardClaimed();
            }

            maze.AddSet(set);
        }

        foreach (AssignmentData savedAssignment in SavedEntries(Maze.Assignments))
        {
            if (!setsById.TryGetValue(savedAssignment.SetId, out AssignmentSet? set))
            {
                throw new JsonException("An assignment refers to an unknown set ID.");
            }

            maze.AddAssignment(new Assignment(savedAssignment.Name, savedAssignment.Location.ToCoordinate(), set)
            {
                IsFound = savedAssignment.Found
            });
        }

        foreach (GuardData savedGuard in SavedEntries(Maze.Guards))
        {
            var guard = new Guard(savedGuard.StartingLocation.ToCoordinate());
            guard.Stun(savedGuard.StunRemaining);
            maze.AddGuard(guard);
            Coordinate location = savedGuard.CurrentLocation.ToCoordinate();
            if (maze.IsWall(location))
            {
                throw new JsonException("A guard cannot be on a wall.");
            }

            guard.Location = location;
        }

        foreach (StoredPowerUpData savedItem in SavedEntries(Maze.StorePowerUps))
        {
            maze.AddItem(savedItem.ToItem());
        }

        foreach (InstantPowerUpData savedItem in SavedEntries(Maze.InstantPowerUps))
        {
            maze.AddItem(new InstantPowerUp(savedItem.Type, savedItem.Location.ToCoordinate()));
        }

        var inventory = new Inventory();
        foreach (StoredPowerUpData savedItem in SavedEntries(Maze.Player.Inventory))
        {
            inventory.Add(savedItem.ToItem());
        }

        Coordinate playerLocation = Maze.Player.Location.ToCoordinate();
        var player = new Player(Maze.Player.Name, playerLocation, inventory, Maze.Player.Lives);
        maze.AddPlayer(player);
        maze.MovePlayer(player, playerLocation);

        return new GameState(maze, MazeId, Status);
    }

    private static StoredPowerUpData ToStoredPowerUp(StoredPowerUp item) =>
        new(item.Type, CoordinateData.From(item.Location));

    private static IEnumerable<T> SavedEntries<T>(T[] entries) where T : class
    {
        foreach (T entry in entries)
        {
            yield return entry ?? throw new JsonException("Save arrays cannot contain null entries.");
        }
    }

    internal sealed record MazeData(
        string Name, int RowSize, int ColumnSize, CoordinateData Entrance, CoordinateData Exit, PlayerData Player,
        WallData[] Walls, GuardData[] Guards, SetData[] AssignmentSets, AssignmentData[] Assignments,
        StoredPowerUpData[] StorePowerUps, InstantPowerUpData[] InstantPowerUps);

    internal readonly record struct CoordinateData(int XAxis, int YAxis)
    {
        internal static CoordinateData From(Coordinate location) => new(location.Row, location.Column);

        internal Coordinate ToCoordinate() => new(XAxis, YAxis);
    }

    internal sealed record PlayerData(string Name, int Lives, CoordinateData Location, StoredPowerUpData[] Inventory);
    internal sealed record WallData(CoordinateData Location);
    internal sealed record GuardData(CoordinateData StartingLocation, CoordinateData CurrentLocation, int StunRemaining);
    internal sealed record SetData(int Id, string Name, bool RewardClaimed);
    internal sealed record AssignmentData(string Name, bool Found, CoordinateData Location, int SetId);
    internal sealed record InstantPowerUpData(InstantPowerUpType Type, CoordinateData Location);

    internal sealed record StoredPowerUpData(StoredPowerUpType Type, CoordinateData Location)
    {
        internal StoredPowerUp ToItem() => new(Type, Location.ToCoordinate());
    }
}
