namespace DungeonEscape.Core.Model;

public sealed class KeySet
{
    private readonly List<Key> keys = [];

    public KeySet(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        Name = name;
    }

    public string Name { get; }
    public IReadOnlyList<Key> Keys => Array.AsReadOnly(keys.ToArray());
    public int CollectedCount => keys.Count(key => key.IsFound);
    public bool IsComplete => keys.Count > 0 && keys.All(key => key.IsFound);
    public bool IsRewardClaimed { get; private set; }

    internal Maze? Maze { get; set; }

    public void MarkRewardClaimed() => IsRewardClaimed = true;

    public bool CollectKey(Key key)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (!keys.Contains(key))
        {
            throw new ArgumentException("The key does not belong to this set.", nameof(key));
        }

        if (key.IsFound)
        {
            return false;
        }

        key.IsFound = true;
        return true;
    }

    internal void AddKey(Key key) => keys.Add(key);

    internal void RemoveKey(Key key) => keys.Remove(key);
}
