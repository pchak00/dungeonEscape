using System.Text.Json;
using System.Text.Json.Serialization;
using UniversityEscape.Core.Logic;

namespace UniversityEscape.Core.Persistence;

public sealed class JsonGamePersistence : IGamePersistence
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper, allowIntegerValues: false) }
    };

    private readonly string path;

    public JsonGamePersistence(string path = "game.json")
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        this.path = Path.GetFullPath(path);
    }

    public void SaveGame(GameState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        string temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";
        bool cleanUpTemporaryFile = false;
        try
        {
            GameSaveData data = GameSaveData.FromState(state);
            // Write to the same directory so the old save stays intact until the replacement is ready.
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
            {
                cleanUpTemporaryFile = true;
                JsonSerializer.Serialize(stream, data, Options);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, path, overwrite: true);
            cleanUpTemporaryFile = false;
        }
        catch (Exception error) when (IsSaveFileError(error))
        {
            throw new GamePersistenceException($"Could not save the game to '{path}'.", error);
        }
        finally
        {
            if (cleanUpTemporaryFile)
            {
                TryDeleteTemporaryFile(temporaryPath);
            }
        }
    }

    public GameState? LoadGame()
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var data = JsonSerializer.Deserialize<GameSaveData>(stream, Options)
                ?? throw new JsonException("Expected a game save object.");
            return data.ToState();
        }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception error) when (IsSaveFileError(error))
        {
            throw new GamePersistenceException($"Could not load the game from '{path}'.", error);
        }
    }

    private static bool IsSaveFileError(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidOperationException;

    private static void TryDeleteTemporaryFile(string temporaryPath)
    {
        try
        {
            File.Delete(temporaryPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Preserve the original save error if temporary-file cleanup also fails.
        }
    }
}
