using System.Text.Json.Serialization;

namespace DungeonEscape.Core.Model;

public interface IItem : IMazeObject;

public enum InstantPowerUpType
{
    ExtraLife,
    [JsonStringEnumMemberName("GET_ASSIGNMENT")]
    KeyMagnet
}

public enum StoredPowerUpType
{
    RemoveWall,
    StunGuard
}

public sealed class InstantPowerUp(InstantPowerUpType type, Coordinate location) : IItem
{
    public InstantPowerUpType Type { get; } = type;
    public Coordinate Location { get; } = location;
}

public sealed class StoredPowerUp(StoredPowerUpType type, Coordinate location) : IItem
{
    public StoredPowerUpType Type { get; } = type;
    public Coordinate Location { get; } = location;
}
