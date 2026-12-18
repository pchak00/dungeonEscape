using UniversityEscape.Core.Model;

namespace UniversityEscape.Core.Logic;

public sealed class GameState
{
    public GameState(Maze maze, int mazeId, GameStatus status)
    {
        ArgumentNullException.ThrowIfNull(maze);
        if (mazeId is not (1 or 2))
        {
            throw new ArgumentOutOfRangeException(nameof(mazeId), mazeId, "Unknown maze ID.");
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
    }

    public Maze Maze { get; }
    public int MazeId { get; }
    public GameStatus Status { get; }
}
