namespace DungeonEscape.Core.Model;

public sealed class Player : IMazeObject
{
    public const int DefaultLives = 3;
    private readonly Inventory inventory;

    public Player(string name, Coordinate startingLocation, Inventory inventory, int lives = DefaultLives)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lives);
        Name = name;
        Location = startingLocation;
        Lives = lives;
        this.inventory = new Inventory(inventory);
    }

    public string Name { get; }
    public Coordinate Location { get; internal set; }
    public int Lives { get; private set; }
    public bool HasLivesRemaining => Lives > 0;
    public Inventory Inventory => new(inventory);

    public void IncrementLife() => Lives++;

    public void DecrementLife()
    {
        if (!HasLivesRemaining)
        {
            throw new InvalidOperationException("The player has no lives left to lose.");
        }

        Lives--;
    }

    public void ResetLives() => ResetLives(DefaultLives);

    internal void ResetLives(int startingLives)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(startingLives);
        Lives = startingLives;
    }

    public void CollectPowerUp(StoredPowerUp item) => inventory.Add(item);

    public void ConsumePowerUp(StoredPowerUp item) => inventory.Remove(item);

    public void ClearInventory() => inventory.Clear();
}
