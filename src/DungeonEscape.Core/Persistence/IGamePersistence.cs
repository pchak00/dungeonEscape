using DungeonEscape.Core.Logic;

namespace DungeonEscape.Core.Persistence;

public interface IGamePersistence
{
    void SaveGame(GameState state);
    GameState? LoadGame();
}
