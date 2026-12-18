namespace DungeonEscape.Core.Model;

public sealed class Key : IMazeObject
{
    public Key(string name, Coordinate location, KeySet set)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(set);
        Name = name;
        Location = location;
        Set = set;
    }

    public string Name { get; }
    public Coordinate Location { get; }
    public KeySet Set { get; }
    public bool IsFound { get; set; }
}
