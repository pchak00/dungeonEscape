using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Persistence;

// The JSON member names follow the Java save format, including its row-first xAxis convention.
internal sealed record GameSaveData(
    int MazeId, GameStatus Status, GameSaveData.MazeData Maze,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? GenerationSeed = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DungeonGeneration? Generation = null)
{
    internal static GameSaveData FromState(GameState state)
    {
        Maze maze = state.Maze;
        Player player = maze.Player ?? throw new InvalidOperationException("The maze has no player to save.");
        var playerData = new PlayerData(
            player.Name, player.Lives, CoordinateData.From(player.Location),
            player.Inventory.PowerUps.Select(ToStoredPowerUp).ToArray());

        var setIds = new Dictionary<KeySet, int>();
        var sets = new List<SetData>();
        foreach (KeySet set in maze.Sets)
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
            maze.Guards.Select(ToGuardData).ToArray(),
            sets.ToArray(),
            maze.Keys.Select(key => new KeyData(
                key.Name, key.IsFound, CoordinateData.From(key.Location), setIds[key.Set])).ToArray(),
            items.OfType<StoredPowerUp>().Select(ToStoredPowerUp).ToArray(),
            items.OfType<InstantPowerUp>().Select(item => new InstantPowerUpData(item.Type, CoordinateData.From(item.Location))).ToArray());
        return new GameSaveData(state.MazeId, state.Status, mazeData, state.LegacyGenerationSeed, state.Generation);
    }

    internal GameState ToState()
    {
        if (Generation is { Configuration: var configuration }
            && (Maze.RowSize != configuration.Rows || Maze.ColumnSize != configuration.Columns))
        {
            throw new JsonException("The saved maze dimensions do not match its generation configuration.");
        }

        if (MazeId == GameState.GeneratedMazeId && Generation is null)
        {
            DungeonGenerator.ValidateDimensions(Maze.RowSize, Maze.ColumnSize);
        }

        string dungeonName = (MazeId, Maze.Name) switch
        {
            (1, "University of Winnipeg") => "The Cellar",
            (2, "University of Manitoba") => "The Catacombs",
            _ => Maze.Name
        };
        bool hasLegacyNames = dungeonName != Maze.Name;
        var maze = new Maze(dungeonName, Maze.RowSize, Maze.ColumnSize, Maze.Entrance.ToCoordinate(), Maze.Exit.ToCoordinate());
        foreach (WallData wall in SavedEntries(Maze.Walls))
        {
            maze.AddWall(new Wall(wall.Location.ToCoordinate()));
        }

        var setsById = new Dictionary<int, KeySet>();
        foreach (SetData savedSet in SavedEntries(Maze.KeySets))
        {
            string name = hasLegacyNames ? DungeonSetName(savedSet.Name) : savedSet.Name;
            var set = new KeySet(name);
            if (savedSet.Id <= 0 || !setsById.TryAdd(savedSet.Id, set))
            {
                throw new JsonException("Key sets must have unique positive IDs.");
            }

            if (savedSet.RewardClaimed)
            {
                set.MarkRewardClaimed();
            }

            maze.AddSet(set);
        }

        foreach (KeyData savedKey in SavedEntries(Maze.Keys))
        {
            if (!setsById.TryGetValue(savedKey.SetId, out KeySet? set))
            {
                throw new JsonException("A key refers to an unknown set ID.");
            }

            string name = hasLegacyNames ? DungeonKeyName(savedKey.Name, set.Name) : savedKey.Name;
            maze.AddKey(new Key(name, savedKey.Location.ToCoordinate(), set)
            {
                IsFound = savedKey.Found
            });
        }

        foreach (GuardData savedGuard in SavedEntries(Maze.Guards))
        {
            Coordinate start = savedGuard.StartingLocation.ToCoordinate();
            var guard = savedGuard.Behaviour is { } behaviour
                ? new Guard(start, behaviour.Type, behaviour.PatrolRoute.Select(cell => cell.ToCoordinate()),
                    behaviour.DetectionRadius)
                : new Guard(start);
            if (savedGuard.Behaviour is { } state)
            {
                guard.RestoreBehaviourState(state.Mode, state.PatrolIndex, state.SkipNextEligibleTurn);
            }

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

        return new GameState(maze, MazeId, Status, GenerationSeed, Generation);
    }

    private static GuardData ToGuardData(Guard guard)
    {
        GuardBehaviourData? behaviour = guard.Type == EnemyType.Hunter ? null : new GuardBehaviourData(
            guard.Type, guard.PatrolRoute.Select(CoordinateData.From).ToArray(), guard.DetectionRadius,
            guard.Mode, guard.PatrolIndex, guard.SkipNextEligibleTurn);
        return new GuardData(CoordinateData.From(guard.StartingLocation), CoordinateData.From(guard.Location),
            guard.StunTurnsRemaining, behaviour);
    }

    private static StoredPowerUpData ToStoredPowerUp(StoredPowerUp item) =>
        new(item.Type, CoordinateData.From(item.Location));

    private static string DungeonSetName(string legacyName) => legacyName switch
    {
        "2450" or "COMP 2450" => "Iron",
        "2140" or "COMP 2140" => "Bone",
        "2160" or "COMP 2160" => "Obsidian",
        _ => legacyName
    };

    private static string DungeonKeyName(string legacyName, string setName) => (legacyName, setName) switch
    {
        ("Phase 2", "Iron") => "Iron Cell Key",
        ("Phase 3", "Iron") => "Iron Gatehouse Key",
        ("Assignment 1", "Bone") => "Bone Crypt Key",
        ("Assignment 2" or "Assignment 4", "Bone") => "Bone Vault Key",
        ("Assignment 3", "Obsidian") => "Obsidian Shrine Key",
        ("Assignment 4", "Obsidian") => "Obsidian Vault Key",
        _ => legacyName
    };

    private static IEnumerable<T> SavedEntries<T>(T[] entries) where T : class
    {
        foreach (T entry in entries)
        {
            yield return entry ?? throw new JsonException("Save arrays cannot contain null entries.");
        }
    }

    internal sealed record MazeData(
        string Name, int RowSize, int ColumnSize, CoordinateData Entrance, CoordinateData Exit, PlayerData Player,
        WallData[] Walls, GuardData[] Guards,
        [property: JsonPropertyName("assignmentSets")] SetData[] KeySets,
        [property: JsonPropertyName("assignments")] KeyData[] Keys,
        StoredPowerUpData[] StorePowerUps, InstantPowerUpData[] InstantPowerUps);

    internal readonly record struct CoordinateData(int XAxis, int YAxis)
    {
        internal static CoordinateData From(Coordinate location) => new(location.Row, location.Column);

        internal Coordinate ToCoordinate() => new(XAxis, YAxis);
    }

    internal sealed record PlayerData(string Name, int Lives, CoordinateData Location, StoredPowerUpData[] Inventory);
    internal sealed record WallData(CoordinateData Location);
    internal sealed record GuardData(CoordinateData StartingLocation, CoordinateData CurrentLocation, int StunRemaining,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GuardBehaviourData? Behaviour = null);

    internal sealed record GuardBehaviourData(EnemyType Type, CoordinateData[] PatrolRoute, int DetectionRadius,
        SentinelMode Mode, int PatrolIndex, bool SkipNextEligibleTurn);
    internal sealed record SetData(int Id, string Name, bool RewardClaimed);
    internal sealed record KeyData(string Name, bool Found, CoordinateData Location, int SetId);
    internal sealed record InstantPowerUpData(InstantPowerUpType Type, CoordinateData Location);

    internal sealed record StoredPowerUpData(StoredPowerUpType Type, CoordinateData Location)
    {
        internal StoredPowerUp ToItem() => new(Type, Location.ToCoordinate());
    }
}
