namespace UniversityEscape.Core.Model;

public sealed class Assignment : IMazeObject
{
    public Assignment(string name, Coordinate location, AssignmentSet set)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentNullException.ThrowIfNull(set);
        Name = name;
        Location = location;
        Set = set;
    }

    public string Name { get; }
    public Coordinate Location { get; }
    public AssignmentSet Set { get; }
    public bool IsFound { get; set; }
}
