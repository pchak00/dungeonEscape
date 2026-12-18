using System.Text.Json.Nodes;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Tests;

public sealed class PersistenceTests : IDisposable
{
    private readonly DirectoryInfo directory = Directory.CreateTempSubdirectory("dungeon-escape-");
    private static readonly string JavaSavePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "JavaSave.json");
    private string SavePath => Path.Combine(directory.FullName, "game.json");

    [Fact]
    public void LoadsTheCommittedJavaSaveAndUpdatesOnlyTheDungeonNames()
    {
        // This fixture was copied from the Java commit a717bb0 with only the player name changed.
        GameEngine engine = Assert.IsType<GameEngine>(GameEngine.ResumeGame(new JsonGamePersistence(JavaSavePath)));
        Assert.Equal(GameStatus.Playing, engine.Status);
        Assert.Equal(1, engine.ActiveMazeId);
        Assert.Equal("The Cellar", engine.ActiveMaze.Name);
        Assert.Equal(new Coordinate(0, 2), engine.Player.Location);
        Assert.Equal(3, engine.Player.Lives);
        Assert.Equal(1, engine.CollectedKeys);
        Assert.Equal("Iron Cell Key", engine.ActiveMaze.Keys[0].Name);
        Assert.Equal(new Coordinate(0, 7), engine.ActiveMaze.Guards[0].Location);
        Assert.Equal(new Coordinate(2, 7), engine.ActiveMaze.Guards[0].StartingLocation);
        Assert.Same(engine.ActiveMaze.Sets[0], engine.ActiveMaze.Keys[0].Set);
        Assert.Contains(engine.ActiveMaze.Items, item => item is InstantPowerUp { Type: InstantPowerUpType.KeyMagnet });

        var persistence = new JsonGamePersistence(SavePath);
        persistence.SaveGame(new GameState(engine.ActiveMaze, 1, engine.Status));

        JsonNode expected = ReadJson(JavaSavePath);
        JsonNode maze = expected["maze"]!;
        maze["name"] = "The Cellar";
        maze["assignmentSets"]![0]!["name"] = "Iron";
        maze["assignmentSets"]![1]!["name"] = "Bone";
        maze["assignments"]![0]!["name"] = "Iron Cell Key";
        maze["assignments"]![1]!["name"] = "Iron Gatehouse Key";
        maze["assignments"]![2]!["name"] = "Bone Crypt Key";
        maze["assignments"]![3]!["name"] = "Bone Vault Key";
        Assert.True(JsonNode.DeepEquals(expected, ReadJson(SavePath)));
    }

    [Fact]
    public void AutosaveAndResumePreserveProgressAndContinueSavingNewTurns()
    {
        var persistence = new JsonGamePersistence(SavePath);
        GameEngine engine = StartGame(persistence);
        Maze maze = engine.ActiveMaze;
        GameState initialSave = Assert.IsType<GameState>(persistence.LoadGame());
        Assert.Equal(maze.Entrance, initialSave.Maze.Player?.Location);

        var deletedWall = new Coordinate(1, 1);
        var collectedItem = new Coordinate(5, 2);
        maze.RemoveItem(Assert.Single(maze.GetItemsAt(collectedItem)));
        maze.Guards[0].Location = new Coordinate(2, 5);
        maze.Guards[0].Stun(12);
        maze.Guards[1].Stun(12);
        maze.Guards[2].Stun(12);
        KeySet completed = maze.Sets[0];
        foreach (Key key in completed.Keys)
        {
            completed.CollectKey(key);
        }

        completed.MarkRewardClaimed();
        engine.Player.DecrementLife();
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, new Coordinate(0, 4)));
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.RemoveWall, maze.Entrance));

        Assert.Equal(TurnOutcome.Success, engine.UseRemoveWallPowerUp(deletedWall).Outcome);
        Assert.Equal(TurnOutcome.Success, engine.MovePlayer(Direction.Right).Outcome);

        GameEngine resumed = Assert.IsType<GameEngine>(GameEngine.ResumeGame(persistence));
        Assert.Equal(new Coordinate(0, 1), resumed.Player.Location);
        Assert.Equal(2, resumed.Player.Lives);
        StoredPowerUp carried = Assert.Single(resumed.Player.Inventory.PowerUps);
        Assert.Equal(StoredPowerUpType.StunGuard, carried.Type);
        Assert.Equal(new Coordinate(0, 4), carried.Location);
        Assert.False(resumed.ActiveMaze.IsWall(deletedWall));
        Assert.Empty(resumed.ActiveMaze.GetItemsAt(collectedItem));
        Assert.Equal(3, resumed.ActiveMaze.Items.Count);
        Assert.Equal(2, resumed.CollectedKeys);
        Assert.True(resumed.ActiveMaze.Sets[0].IsRewardClaimed);
        Assert.All(resumed.ActiveMaze.Sets[0].Keys, key => Assert.Same(resumed.ActiveMaze.Sets[0], key.Set));
        Assert.Equal(new Coordinate(2, 5), resumed.ActiveMaze.Guards[0].Location);
        Assert.Equal(new Coordinate(2, 7), resumed.ActiveMaze.Guards[0].StartingLocation);
        Assert.Equal(10, resumed.ActiveMaze.Guards[0].StunTurnsRemaining);

        Assert.Equal(TurnOutcome.Success, resumed.MovePlayer(Direction.Right).Outcome);
        GameState laterSave = Assert.IsType<GameState>(persistence.LoadGame());
        Assert.Equal(new Coordinate(0, 2), laterSave.Maze.Player?.Location);
        Assert.Equal(9, laterSave.Maze.Guards[0].StunTurnsRemaining);
    }

    [Fact]
    public void InvalidActionsDoNotReplaceTheSaveFile()
    {
        var persistence = new JsonGamePersistence(SavePath);
        GameEngine engine = StartGame(persistence);
        var priorWriteTime = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(SavePath, priorWriteTime);

        Assert.False(engine.MovePlayer(Direction.Up).TurnConsumed);
        Assert.False(engine.UseStunPowerUp(1).TurnConsumed);
        Assert.Equal(priorWriteTime, File.GetLastWriteTimeUtc(SavePath));
    }

    [Theory]
    [InlineData(1, Player.DefaultLives)]
    [InlineData(2, 1)]
    public void AutosaveCapturesTheStateAfterThePlayerIsCaught(int startingLives, int savedLives)
    {
        var persistence = new JsonGamePersistence(SavePath);
        GameEngine engine = StartGame(persistence, startingLives);
        Maze maze = engine.ActiveMaze;
        var removedWall = new Coordinate(1, 1);
        maze.RemoveWall(maze.GetWallAt(removedWall));
        maze.Guards[0].Location = new Coordinate(0, 1);

        Assert.Equal(TurnOutcome.Captured, engine.MovePlayer(Direction.Right).Outcome);

        GameState saved = Assert.IsType<GameState>(persistence.LoadGame());
        Assert.Equal(savedLives, saved.Maze.Player?.Lives);
        Assert.Equal(maze.Entrance, saved.Maze.Player?.Location);
        Assert.Equal(startingLives == 1, saved.Maze.IsWall(removedWall));
        Assert.Equal(saved.Maze.Guards[0].StartingLocation, saved.Maze.Guards[0].Location);
    }

    [Fact]
    public void SavesMazeCompletionAndTheNextMazeWhileOnlyResumingInProgressGames()
    {
        var persistence = new JsonGamePersistence(SavePath);
        GameEngine engine = StartGame(persistence);
        Maze maze = engine.ActiveMaze;
        maze.Keys[0].Set.CollectKey(maze.Keys[0]);
        maze.Keys[2].Set.CollectKey(maze.Keys[2]);
        maze.MovePlayer(engine.Player, new Coordinate(5, 6));
        Assert.Equal(TurnOutcome.MazeEscaped, engine.MovePlayer(Direction.Right).Outcome);

        GameState completed = Assert.IsType<GameState>(persistence.LoadGame());
        Assert.Equal(GameStatus.MazeCompleted, completed.Status);
        Assert.Null(GameEngine.ResumeGame(persistence));

        engine.StartMaze(2);
        GameEngine resumed = Assert.IsType<GameEngine>(GameEngine.ResumeGame(persistence));
        Assert.Equal(2, resumed.ActiveMazeId);
        Assert.Equal(GameStatus.Playing, resumed.Status);
    }

    [Fact]
    public void ProceduralSaveResumesProgressAndLastLifeRestartsTheOriginalLayout()
    {
        var persistence = new JsonGamePersistence(SavePath);
        var engine = new GameEngine(new Player("Prisoner", new Coordinate(0, 0), new Inventory(), lives: 1), persistence);
        engine.StartGeneratedMaze(11, 16, seed: -4321);
        Maze original = engine.ActiveMaze;
        Wall wall = original.Walls[0];
        IItem item = original.Items[0];
        Guard guard = Assert.Single(original.Guards);
        original.RemoveItem(item);
        original.Keys[0].Set.CollectKey(original.Keys[0]);
        guard.Stun(10);
        engine.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.RemoveWall, original.Entrance));
        Assert.Equal(TurnOutcome.Success, engine.UseRemoveWallPowerUp(wall.Location).Outcome);

        GameEngine resumed = Assert.IsType<GameEngine>(GameEngine.ResumeGame(persistence));
        Maze current = resumed.ActiveMaze;
        Assert.Equal(GameState.GeneratedMazeId, resumed.ActiveMazeId);
        Assert.Equal(1, resumed.CollectedKeys);
        Assert.False(current.IsWall(wall.Location));
        Assert.Empty(current.GetItemsAt(item.Location));
        Assert.Equal(9, current.Guards[0].StunTurnsRemaining);

        current.Guards[0].Location = current.Entrance;
        resumed.Player.CollectPowerUp(new StoredPowerUp(StoredPowerUpType.StunGuard, current.Entrance));
        TurnResult capture = resumed.UseStunPowerUp(1);
        Assert.Equal(TurnOutcome.Captured, capture.Outcome);
        Assert.Contains(new GameEvent(GameEventType.MazeRestarted), capture.Events);
        Assert.Equal(Player.DefaultLives, resumed.Player.Lives);
        Assert.True(resumed.Player.Inventory.IsEmpty);
        Assert.Equal(0, resumed.CollectedKeys);

        GameState restarted = Assert.IsType<GameState>(persistence.LoadGame());
        Maze fresh = restarted.Maze;
        Assert.Equal(-4321, restarted.GenerationSeed);
        Assert.Equal((11, 16), (fresh.RowCount, fresh.ColumnCount));
        Assert.Equal(original.Entrance, fresh.Player?.Location);
        Assert.Equal(original.Exit, fresh.Exit);
        Assert.True(fresh.IsWall(wall.Location));
        Assert.Equal(original.Keys.Select(key => key.Location), fresh.Keys.Select(key => key.Location));
        Assert.Equal(guard.StartingLocation, Assert.Single(fresh.Guards).Location);
        Assert.Equal(0, fresh.Guards[0].StunTurnsRemaining);
        Assert.Equal(original.Items.Select(powerUp => powerUp.Location).Append(item.Location).OrderBy(p => (p.Row, p.Column)),
            fresh.Items.Select(powerUp => powerUp.Location).OrderBy(p => (p.Row, p.Column)));
    }

    [Fact]
    public void MissingSaveReturnsNoGame()
    {
        var persistence = new JsonGamePersistence(SavePath);
        Assert.Null(persistence.LoadGame());
        Assert.Null(GameEngine.ResumeGame(persistence));
        Assert.False(File.Exists(SavePath));
    }

    [Theory]
    [InlineData("not JSON")]
    [InlineData("null")]
    [InlineData("{}")]
    public void MalformedFilesReportPersistenceErrors(string contents)
    {
        File.WriteAllText(SavePath, contents);
        Assert.Throws<GamePersistenceException>(() => new JsonGamePersistence(SavePath).LoadGame());
        Assert.Equal(contents, File.ReadAllText(SavePath));
    }

    [Theory]
    [InlineData("setId", 99)]
    [InlineData("found", null)]
    public void InvalidKeyStateIsRejected(string member, int? value)
    {
        JsonNode data = ReadJson(JavaSavePath);
        data["maze"]!["assignments"]![0]![member] = value is int number ? JsonValue.Create(number) : null;
        File.WriteAllText(SavePath, data.ToJsonString());

        Assert.Throws<GamePersistenceException>(() => new JsonGamePersistence(SavePath).LoadGame());
    }

    [Fact]
    public void FailedSerializationPreservesTheLastGoodSaveAndCleansUpTheTemporaryFile()
    {
        var persistence = new JsonGamePersistence(SavePath);
        GameEngine engine = StartGame(persistence);
        string previous = File.ReadAllText(SavePath);
        engine.Player.CollectPowerUp(new StoredPowerUp((StoredPowerUpType)999, engine.Player.Location));

        Assert.Throws<GamePersistenceException>(
            () => persistence.SaveGame(new GameState(engine.ActiveMaze, 1, engine.Status)));

        Assert.Equal(previous, File.ReadAllText(SavePath));
        Assert.Empty(directory.EnumerateFiles("*.tmp"));
    }

    public void Dispose() => directory.Delete(recursive: true);

    private static GameEngine StartGame(IGamePersistence persistence, int lives = Player.DefaultLives)
    {
        var engine = new GameEngine(new Player("Prisoner", new Coordinate(0, 0), new Inventory(), lives), persistence);
        engine.StartMaze(1);
        return engine;
    }

    private static JsonNode ReadJson(string path) => JsonNode.Parse(File.ReadAllText(path))!;
}
