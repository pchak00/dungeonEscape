namespace UniversityEscape.Core.Model;

public sealed class AssignmentSet
{
    private readonly List<Assignment> assignments = [];

    public AssignmentSet(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
    }

    public string Name { get; }
    public IReadOnlyList<Assignment> Assignments => Array.AsReadOnly(assignments.ToArray());
    public int CollectedCount => assignments.Count(assignment => assignment.IsFound);
    public bool IsComplete => assignments.Count > 0 && assignments.All(assignment => assignment.IsFound);
    public bool IsRewardClaimed { get; private set; }

    internal Maze? Maze { get; set; }

    public void MarkRewardClaimed() => IsRewardClaimed = true;

    public bool CollectAssignment(Assignment assignment)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        if (!assignments.Contains(assignment))
        {
            throw new ArgumentException("The assignment does not belong to this set.", nameof(assignment));
        }

        if (assignment.IsFound)
        {
            return false;
        }

        assignment.IsFound = true;
        return true;
    }

    internal void AddAssignment(Assignment assignment) => assignments.Add(assignment);

    internal void RemoveAssignment(Assignment assignment) => assignments.Remove(assignment);
}
