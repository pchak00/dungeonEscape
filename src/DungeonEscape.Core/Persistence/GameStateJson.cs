using System.Text.Json;
using System.Text.Json.Serialization;
using DungeonEscape.Core.Logic;

namespace DungeonEscape.Core.Persistence;

/// <summary>Serializes a complete game state in the same format as local JSON saves.</summary>
public static class GameStateJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false) }
    };

    public static string Serialize(GameState state) =>
        JsonSerializer.Serialize(GameSaveData.FromState(state), Options);

    public static GameState Deserialize(string json, int maximumDimension)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maximumDimension);
        GameSaveData data = RequireSave(JsonSerializer.Deserialize<GameSaveData>(json, Options));
        if (data.Maze.RowSize > maximumDimension || data.Maze.ColumnSize > maximumDimension)
        {
            throw new JsonException("Snapshot dimensions exceed the supported limit.");
        }

        return data.ToState();
    }

    internal static void Write(Stream stream, GameState state) =>
        JsonSerializer.Serialize(stream, GameSaveData.FromState(state), Options);

    internal static GameState Read(Stream stream) =>
        RequireSave(JsonSerializer.Deserialize<GameSaveData>(stream, Options)).ToState();

    private static GameSaveData RequireSave(GameSaveData? data) => data ?? throw new JsonException("Expected a game save object.");
}
