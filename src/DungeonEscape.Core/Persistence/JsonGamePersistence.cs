using System.Text.Json;
using DungeonEscape.Core.Logic;

namespace DungeonEscape.Core.Persistence;

public sealed class JsonGamePersistence : IGamePersistence
{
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
            // Write to the same directory so the old save stays intact until the replacement is ready.
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write))
            {
                cleanUpTemporaryFile = true;
                GameStateJson.Write(stream, state);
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
            return GameStateJson.Read(stream);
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
