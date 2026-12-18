using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public enum Direction
{
    Up,
    Down,
    Right,
    Left
}

internal static class GridMovement
{
    // Preserve the original BFS preference among equally short routes.
    private static readonly Direction[] SearchOrder = [Direction.Down, Direction.Left, Direction.Up, Direction.Right];

    internal static IEnumerable<Coordinate> WalkableNeighbors(Maze maze, Coordinate origin) =>
        WalkableNeighbors(maze.RowCount, maze.ColumnCount, origin, location => !maze.IsWall(location));

    internal static IEnumerable<Coordinate> WalkableNeighbors(int rows, int columns, Coordinate origin,
        Func<Coordinate, bool> isWalkable)
    {
        foreach (Direction direction in SearchOrder)
        {
            if (GetDestination(rows, columns, origin, direction) is Coordinate neighbor && isWalkable(neighbor))
            {
                yield return neighbor;
            }
        }
    }

    internal static Coordinate? GetDestination(Maze maze, Coordinate origin, Direction direction) =>
        GetDestination(maze.RowCount, maze.ColumnCount, origin, direction);

    internal static Coordinate? GetDestination(int rows, int columns, Coordinate origin, Direction direction)
    {
        (int rowOffset, int columnOffset) = direction switch
        {
            Direction.Up => (-1, 0),
            Direction.Down => (1, 0),
            Direction.Right => (0, 1),
            Direction.Left => (0, -1),
            _ => throw new ArgumentOutOfRangeException(nameof(direction))
        };

        int row = origin.Row + rowOffset;
        int column = origin.Column + columnOffset;
        return row >= 0 && row < rows && column >= 0 && column < columns
            ? new Coordinate(row, column)
            : null;
    }
}
