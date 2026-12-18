using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Tests;

public sealed class MazeFactoryTests
{
    [Fact]
    public void CellarMatchesOriginalLayout()
    {
        AssertLayout(1, """
            The Cellar
            6 x 8
            Entrance: 0,0
            Exit: 5,7
            E.......
            .##.###.
            ........
            .##..#..
            ....#...
            .......X
            Guard: 2,7 -> 2,7 (0)
            Guard: 1,3 -> 1,3 (0)
            Guard: 5,0 -> 5,0 (0)
            Item: ExtraLife at 5,2
            Item: StunGuard at 0,4
            Item: KeyMagnet at 2,6
            Item: RemoveWall at 5,4
            Set: Iron
            Set: Bone
            Key: Iron / Iron Cell Key at 0,2
            Key: Iron / Iron Gatehouse Key at 4,7
            Key: Bone / Bone Crypt Key at 2,3
            Key: Bone / Bone Vault Key at 5,1
            """);
    }

    [Fact]
    public void CatacombsMatchesOriginalLayout()
    {
        AssertLayout(2, """
            The Catacombs
            9 x 12
            Entrance: 0,0
            Exit: 8,11
            E...........
            .###.###.##.
            ............
            .#.##.##.#..
            ..........#.
            ###.#.###...
            ............
            .##.###.#.#.
            ...........X
            Guard: 2,5 -> 2,5 (0)
            Guard: 4,11 -> 4,11 (0)
            Guard: 6,0 -> 6,0 (0)
            Guard: 6,10 -> 6,10 (0)
            Item: ExtraLife at 4,1
            Item: KeyMagnet at 2,9
            Item: StunGuard at 0,5
            Item: RemoveWall at 6,4
            Set: Iron
            Set: Bone
            Set: Obsidian
            Key: Iron / Iron Cell Key at 0,3
            Key: Iron / Iron Gatehouse Key at 4,5
            Key: Bone / Bone Crypt Key at 2,2
            Key: Bone / Bone Vault Key at 6,7
            Key: Obsidian / Obsidian Shrine Key at 2,11
            Key: Obsidian / Obsidian Vault Key at 8,3
            """);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void RebuildingAMazeDoesNotRetainProgress(int mazeId)
    {
        var factory = new MazeFactory();
        Maze original = factory.CreateMaze(mazeId);
        Wall removedWall = original.Walls[0];
        IItem removedItem = original.Items[0];
        original.RemoveWall(removedWall);
        original.RemoveItem(removedItem);
        original.Guards[0].Location = original.Entrance;
        original.Guards[0].Stun(5);
        original.Keys[0].Set.CollectKey(original.Keys[0]);
        original.Sets[0].MarkRewardClaimed();
        original.AddPlayer(new Player("Prisoner", original.Entrance, new Inventory()));

        Maze rebuilt = factory.CreateMaze(mazeId);

        Assert.True(rebuilt.IsWall(removedWall.Location));
        Assert.NotEmpty(rebuilt.GetItemsAt(removedItem.Location));
        Assert.Equal(rebuilt.Guards[0].StartingLocation, rebuilt.Guards[0].Location);
        Assert.False(rebuilt.Guards[0].IsStunned);
        Assert.All(rebuilt.Keys, key => Assert.False(key.IsFound));
        Assert.All(rebuilt.Sets, set => Assert.False(set.IsRewardClaimed));
        Assert.Null(rebuilt.Player);
    }

    [Fact]
    public void RejectsUnknownMazeId()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new MazeFactory().CreateMaze(3));
    }

    // The expected layouts were captured from the Java MazeFactory.
    private static void AssertLayout(int mazeId, string expected)
    {
        Maze maze = new MazeFactory().CreateMaze(mazeId);
        List<string> lines =
        [
            maze.Name,
            $"{maze.RowCount} x {maze.ColumnCount}",
            $"Entrance: {Format(maze.Entrance)}",
            $"Exit: {Format(maze.Exit)}"
        ];

        int wallCount = 0;
        for (int row = 0; row < maze.RowCount; row++)
        {
            var cells = new char[maze.ColumnCount];
            for (int column = 0; column < maze.ColumnCount; column++)
            {
                var location = new Coordinate(row, column);
                cells[column] = maze.GetCellTypeAt(location) switch
                {
                    CellType.Floor => '.',
                    CellType.Wall => '#',
                    CellType.Entrance => 'E',
                    CellType.Exit => 'X',
                    _ => throw new InvalidOperationException("Unknown cell type.")
                };
                if (cells[column] == '#')
                {
                    Assert.Equal(location, maze.GetWallAt(location).Location);
                    wallCount++;
                }
            }

            lines.Add(new string(cells));
        }

        Assert.Equal(wallCount, maze.Walls.Count);
        foreach (Guard guard in maze.Guards)
        {
            lines.Add($"Guard: {Format(guard.StartingLocation)} -> {Format(guard.Location)} ({guard.StunTurnsRemaining})");
        }

        foreach (IItem item in maze.Items)
        {
            string type = item switch
            {
                InstantPowerUp instant => instant.Type.ToString(),
                StoredPowerUp stored => stored.Type.ToString(),
                _ => throw new InvalidOperationException("Unknown power-up type.")
            };
            lines.Add($"Item: {type} at {Format(item.Location)}");
        }

        foreach (KeySet set in maze.Sets)
        {
            Assert.Equal(maze.Keys.Where(key => key.Set == set), set.Keys);
            lines.Add($"Set: {set.Name}");
        }

        foreach (Key key in maze.Keys)
        {
            lines.Add($"Key: {key.Set.Name} / {key.Name} at {Format(key.Location)}");
        }

        Assert.Equal(expected.ReplaceLineEndings("\n"), string.Join('\n', lines));
    }

    private static string Format(Coordinate location) => $"{location.Row},{location.Column}";
}
