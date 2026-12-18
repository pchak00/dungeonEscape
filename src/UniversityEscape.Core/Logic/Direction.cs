using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public enum Direction
{
    Up,
    Down,
    Right,
    Left
}

internal static class GridMovement
{
    internal static Coordinate? GetDestination(Maze maze, Coordinate origin, Direction direction)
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
        return row >= 0 && row < maze.RowCount && column >= 0 && column < maze.ColumnCount
            ? new Coordinate(row, column)
            : null;
    }
}
