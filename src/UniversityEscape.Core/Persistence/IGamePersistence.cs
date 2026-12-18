using UniversityEscape.Core.Logic;

namespace UniversityEscape.Core.Persistence;

public interface IGamePersistence
{
    void SaveGame(GameState state);
    GameState? LoadGame();
}
