using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Model;

namespace DungeonEscape.Core.Logic;

public sealed class GameState
{
    public const int GeneratedMazeId = 3;

    public GameState(Maze maze, int mazeId, GameStatus status) : this(maze, mazeId, status, null)
    {
    }

    public GameState(Maze maze, int mazeId, GameStatus status, int? generationSeed)
        : this(maze, mazeId, status, generationSeed, null)
    {
    }

    public GameState(Maze maze, DungeonGeneration generation, GameStatus status)
        : this(maze, GeneratedMazeId, status, null, generation)
    {
    }

    internal GameState(Maze maze, int mazeId, GameStatus status, int? legacySeed, DungeonGeneration? generation)
    {
        ArgumentNullException.ThrowIfNull(maze);
        if (mazeId is not (1 or 2 or GeneratedMazeId))
        {
            throw new ArgumentOutOfRangeException(nameof(mazeId), mazeId, "Unknown maze ID.");
        }

        if ((mazeId == GeneratedMazeId) != (legacySeed.HasValue || generation is not null)
            || (legacySeed.HasValue && generation is not null))
        {
            throw new ArgumentException("Generated dungeons require one set of generation metadata.");
        }

        if (generation is not null)
        {
            ValidateGeneratedMaze(maze, generation);
        }
        else if (legacySeed.HasValue)
        {
            DungeonGenerator.ValidateDimensions(maze.RowCount, maze.ColumnCount);
        }

        if (status is not (GameStatus.Playing or GameStatus.MazeCompleted))
        {
            throw new ArgumentOutOfRangeException(nameof(status), status, "The maze must be started.");
        }

        if (maze.Player is not { HasLivesRemaining: true })
        {
            throw new ArgumentException("The maze must have a player with lives remaining.", nameof(maze));
        }

        Maze = maze;
        MazeId = mazeId;
        Status = status;
        Generation = generation;
        LegacyGenerationSeed = legacySeed;
    }

    public Maze Maze { get; }
    public int MazeId { get; }
    public GameStatus Status { get; }
    public DungeonGeneration? Generation { get; }
    public int? GenerationSeed => Generation?.Seed ?? LegacyGenerationSeed;
    internal int? LegacyGenerationSeed { get; }

    internal static void ValidateGeneratedMaze(Maze maze, DungeonGeneration generation)
    {
        DungeonConfiguration configuration = generation.Configuration;
        ArgumentNullException.ThrowIfNull(configuration);
        if (maze.RowCount != configuration.Rows || maze.ColumnCount != configuration.Columns
            || maze.Keys.Count != configuration.KeyCount)
        {
            throw new ArgumentException("The maze dimensions and key count must match its generation configuration.",
                nameof(maze));
        }
    }
}
