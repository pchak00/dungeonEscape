namespace DungeonEscape.Api.Services;

// Only coordination is cached. The gameplay engine always starts from a committed snapshot.
internal sealed class SessionGates(int capacity, TimeSpan idleTimeout, TimeProvider clock)
{
    private readonly object sync = new();
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    internal sealed class Entry
    {
        internal SemaphoreSlim Gate { get; } = new(1, 1);
        internal int Users { get; set; }
        internal DateTimeOffset LastUsed { get; set; }
        internal bool Forget { get; set; }
    }

    internal Entry? Acquire(string key, bool existingOnly = false)
    {
        lock (sync)
        {
            if (!entries.TryGetValue(key, out Entry? entry))
            {
                if (existingOnly)
                {
                    return null;
                }

                if (entries.Count >= capacity)
                {
                    EvictIdleLocked(clock.GetUtcNow());
                    if (entries.Count >= capacity)
                    {
                        return null;
                    }
                }

                entry = new Entry();
                entries.Add(key, entry);
            }

            entry.Users++;
            return entry;
        }
    }

    internal void Release(string key, Entry entry, bool forget)
    {
        lock (sync)
        {
            entry.Users--;
            entry.LastUsed = clock.GetUtcNow();
            entry.Forget |= forget;
            if (entry.Users == 0 && entry.Forget)
            {
                entries.Remove(key);
                entry.Gate.Dispose();
            }
        }
    }

    internal void EvictIdle()
    {
        lock (sync)
        {
            EvictIdleLocked(clock.GetUtcNow());
        }
    }

    internal string[] ActiveKeys()
    {
        lock (sync)
        {
            return entries.Where(pair => pair.Value.Users > 0).Select(pair => pair.Key).ToArray();
        }
    }

    private void EvictIdleLocked(DateTimeOffset now)
    {
        foreach (var (key, entry) in entries)
        {
            if (entry.Users == 0 && now - entry.LastUsed >= idleTimeout)
            {
                entries.Remove(key);
                entry.Gate.Dispose();
            }
        }
    }
}
