using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Generation;

public sealed record DungeonGeneration(int Seed, DungeonConfiguration Configuration);

public interface IDungeonGenerator
{
    Maze Generate(DungeonGeneration generation);
}
