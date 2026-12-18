using System.Buffers.Binary;
using System.Security.Cryptography;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Services;

internal sealed class GameEngineFactory(IDungeonGenerator generator)
{
    internal const int MaximumNameLength = 40;
    private static readonly int[] PredefinedIds = [1, 2];

    internal GameEngine Create(string name, PathfindingAlgorithm algorithm) =>
        new(new Player(name, default, new Inventory()), null, generator,
            pathfinder: algorithm == PathfindingAlgorithm.AStar ? new AStarPathfinder() : new PathFinder());

    internal GameEngine Restore(GameState state, GameSessionRow session)
    {
        Span<byte> input = stackalloc byte[24];
        session.Id.TryWriteBytes(input);
        BinaryPrimitives.WriteInt64LittleEndian(input[16..], session.Revision);
        int seed = BinaryPrimitives.ReadInt32LittleEndian(SHA256.HashData(input));
        return GameEngine.Restore(state, dungeonGenerator: generator, gameplayRandom: new Random(seed),
            pathfinder: session.Pathfinding == PathfindingAlgorithm.AStar ? new AStarPathfinder() : new PathFinder());
    }

    internal DungeonCatalog GetCatalog()
    {
        var factory = new MazeFactory();
        PredefinedDungeon[] predefined = PredefinedIds.Select(id =>
        {
            Maze maze = factory.CreateMaze(id);
            return new PredefinedDungeon(id, maze.Name, maze.RowCount, maze.ColumnCount);
        }).ToArray();

        return new DungeonCatalog(predefined, Enum.GetValues<DungeonMode>(),
            new ClassicDimensions(DungeonGenerator.MinimumDimension, DungeonGenerator.MaximumDimension),
            Enum.GetValues<PathfindingAlgorithm>());
    }

    internal static string? ValidateSelection(DungeonSelection? selection) => selection switch
    {
        { Mode: DungeonMode.Predefined, DungeonId: int id, Seed: null, Difficulty: null, Rows: null, Columns: null }
            when PredefinedIds.Contains(id) => null,
        { Mode: DungeonMode.Procedural, Difficulty: Difficulty difficulty, DungeonId: null, Rows: null, Columns: null }
            when Enum.IsDefined(difficulty) => null,
        { Mode: DungeonMode.Classic, Rows: int rows, Columns: int columns, DungeonId: null, Difficulty: null }
            when IsClassicDimension(rows) && IsClassicDimension(columns) => null,
        { Mode: DungeonMode.Predefined } => "Choose an available predefined dungeon ID without generation settings.",
        { Mode: DungeonMode.Procedural } => "Choose a difficulty preset and an optional integer seed.",
        { Mode: DungeonMode.Classic } => $"Choose rows and columns from {DungeonGenerator.MinimumDimension} through "
            + $"{DungeonGenerator.MaximumDimension} and an optional integer seed.",
        _ => "Choose a dungeon mode."
    };

    internal static void StartDungeon(GameEngine engine, DungeonSelection selection)
    {
        switch (selection.Mode)
        {
            case DungeonMode.Predefined:
                engine.StartMaze(selection.DungeonId!.Value);
                break;
            case DungeonMode.Procedural:
                engine.StartProceduralDungeon(DungeonDifficulties.GetConfiguration(selection.Difficulty!.Value), selection.Seed);
                break;
            case DungeonMode.Classic:
                engine.StartGeneratedMaze(selection.Rows!.Value, selection.Columns!.Value, selection.Seed);
                break;
            default:
                throw new InvalidOperationException("A validated dungeon mode is required.");
        }
    }

    private static bool IsClassicDimension(int size) =>
        size is >= DungeonGenerator.MinimumDimension and <= DungeonGenerator.MaximumDimension;
}
