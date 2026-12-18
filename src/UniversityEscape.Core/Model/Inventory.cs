namespace UniversityEscape.Core.Model;

public sealed class Inventory
{
    private readonly List<StoredPowerUp> powerUps = [];

    public Inventory()
    {
    }

    public Inventory(Inventory inventory)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        powerUps.AddRange(inventory.powerUps);
    }

    public IReadOnlyList<StoredPowerUp> PowerUps => Array.AsReadOnly(powerUps.ToArray());
    public bool IsEmpty => powerUps.Count == 0;

    public void Add(StoredPowerUp item)
    {
        ArgumentNullException.ThrowIfNull(item);
        powerUps.Add(item);
    }

    public void Remove(StoredPowerUp item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (!powerUps.Remove(item))
        {
            throw new ArgumentException("The power-up is not in this inventory.", nameof(item));
        }
    }

    public int CountPowerUps(StoredPowerUpType type) => powerUps.Count(powerUp => powerUp.Type == type);

    public void Clear() => powerUps.Clear();
}
