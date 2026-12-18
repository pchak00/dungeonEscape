using System.Text.Json;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Core.Generation;
using DungeonEscape.Core.Logic;
using DungeonEscape.Core.Persistence;

namespace DungeonEscape.Api.Persistence;

internal static class SessionSnapshot
{
    internal const int Version = 1;
    private const int MaxDimension = DungeonConfiguration.MaximumDimension;

    internal static (GameState Game, GameplayEvent[] Events) Read(GameSessionRow row)
    {
        if (row.SnapshotVersion != Version || !Enum.IsDefined(row.Mode) || !Enum.IsDefined(row.Pathfinding)
            || row.CurrentRunId == Guid.Empty || row.Revision < 0 || row.TurnCount < 0
            || row.CaptureCount < 0 || row.CaptureCount > row.TurnCount)
        {
            throw new JsonException("Invalid or unsupported session metadata.");
        }

        GameState state = GameStateJson.Deserialize(row.Snapshot, MaxDimension);
        bool validMode = row.Mode switch
        {
            DungeonMode.Procedural => row.Difficulty is { } difficulty && Enum.IsDefined(difficulty)
                && state.Generation is not null,
            DungeonMode.Predefined => row.Difficulty is null && state.MazeId is 1 or 2,
            DungeonMode.Classic => row.Difficulty is null && state.MazeId == GameState.GeneratedMazeId
                && state.Generation is null,
            _ => false
        };
        bool validScore = state.Status == GameStatus.MazeCompleted ? row.FinalScore is >= 0 : row.FinalScore is null;
        if (!validMode || state.Status != row.Status || !validScore)
        {
            throw new JsonException("Session metadata does not match the game snapshot.");
        }

        GameplayEvent[] events = JsonSerializer.Deserialize<GameplayEvent[]>(row.EventsJson)
            ?? throw new JsonException("Expected gameplay events.");
        if (events.Any(item => item is null || !Enum.IsDefined(item.Type) || item.Data is null))
        {
            throw new JsonException("Invalid gameplay event.");
        }

        return (state, events);
    }
}
