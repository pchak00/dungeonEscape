namespace UniversityEscape.Core.Model;

public readonly record struct Coordinate
{
    public Coordinate(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfNegative(column);
        Row = row;
        Column = column;
    }

    public int Row { get; }
    public int Column { get; }
}
