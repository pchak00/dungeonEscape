using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Api.Services;

internal sealed class GameEngineFactory
{
    internal const int MaximumNameLength = 40;
    private static readonly int[] PredefinedIds = [1, 2];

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

}
