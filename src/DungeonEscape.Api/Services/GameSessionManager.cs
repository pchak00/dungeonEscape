using System.Collections.Concurrent;
using System.Security.Cryptography;
using DungeonEscape.Api.Contracts;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace DungeonEscape.Api.Services;

internal sealed class GameSessionManager(GameEngineFactory factory, TimeProvider clock, IOptions<GameSessionOptions> options,
    ILogger<GameSessionManager> logger)
{
    private const int TokenBytes = 32;
    private const int TokenLength = 43;
    private readonly ConcurrentDictionary<string, GameSession> sessions = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim availableSlots = new(options.Value.MaximumSessions, options.Value.MaximumSessions);

    internal GameOperation Create(CreateGameRequest request)
    {
        string? name = request.PlayerName?.Trim();
        if (string.IsNullOrWhiteSpace(name) || name.Length > GameEngineFactory.MaximumNameLength || name.Any(char.IsControl))
        {
            return GameOperation.Invalid($"Enter a display name of 1 to {GameEngineFactory.MaximumNameLength} characters.");
        }

        if (GameEngineFactory.ValidateSelection(request.Dungeon) is { } error)
        {
            return GameOperation.Invalid(error);
        }

        if (!availableSlots.Wait(0))
        {
            ExpireInactive();
            if (!availableSlots.Wait(0))
            {
                logger.LogWarning("Game session capacity reached ({Capacity})", options.Value.MaximumSessions);
                return new GameOperation(Problem: new GameProblem(StatusCodes.Status503ServiceUnavailable,
                    "session-capacity", "The game server is full. Try again later."));
            }
        }

        bool registered = false;
        try
        {
            PathfindingAlgorithm algorithm = request.Pathfinding ?? PathfindingAlgorithm.Bfs;
            DungeonSelection selection = request.Dungeon!;
            var engine = factory.Create(name, algorithm);
            GameEngineFactory.StartDungeon(engine, selection);
            GameSession session;
            GameSnapshot state;
            do
            {
                string id = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(TokenBytes));
                session = new GameSession(id, engine, selection, algorithm, clock.GetUtcNow());
                state = session.Snapshot();
                registered = sessions.TryAdd(id, session);
            }
            while (!registered);

            logger.LogInformation("Created {DungeonMode} game using {PathfindingAlgorithm}", selection.Mode, algorithm);
            return new GameOperation(state);
        }
        finally
        {
            if (!registered)
            {
                availableSlots.Release();
            }
        }
    }

    internal Task<GameOperation> ReadAsync(string id, CancellationToken cancellationToken) =>
        AccessAsync(id, null, session => new GameOperation(session.Snapshot()), cancellationToken);

    internal Task<GameOperation> MoveAsync(string id, MoveRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.Move(request.Direction), cancellationToken);

    internal Task<GameOperation> UsePowerUpAsync(string id, PowerUpRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.UsePowerUp(request), cancellationToken);

    internal Task<GameOperation> RestartAsync(string id, RestartRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.Restart(), cancellationToken);

    internal Task<GameOperation> NextDungeonAsync(string id, NextDungeonRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.NextDungeon(request.Dungeon), cancellationToken);

    internal Task<GameOperation> DeleteAsync(string id, long? revision, CancellationToken cancellationToken) =>
        ChangeAsync(id, revision, session =>
        {
            Remove(session);
            logger.LogInformation("Ended a game session");
            return new GameOperation();
        }, cancellationToken);

    internal void ExpireInactive()
    {
        foreach (GameSession session in sessions.Values)
        {
            if (!session.Gate.Wait(0))
            {
                continue;
            }

            try
            {
                if (!session.Removed && IsExpired(session, clock.GetUtcNow()))
                {
                    Expire(session);
                }
            }
            finally
            {
                session.Gate.Release();
            }
        }
    }

    private Task<GameOperation> ChangeAsync(string id, long? revision, Func<GameSession, GameOperation> change,
        CancellationToken cancellationToken) =>
        revision is >= 0
            ? AccessAsync(id, revision, change, cancellationToken)
            : Task.FromResult(GameOperation.Invalid("Supply a non-negative expectedRevision."));

    private async Task<GameOperation> AccessAsync(string id, long? revision, Func<GameSession, GameOperation> operation,
        CancellationToken cancellationToken)
    {
        if (id.Length != TokenLength || !sessions.TryGetValue(id, out GameSession? session))
        {
            return GameOperation.Missing();
        }

        await session.Gate.WaitAsync(cancellationToken);
        try
        {
            if (session.Removed)
            {
                return GameOperation.Missing();
            }

            DateTimeOffset now = clock.GetUtcNow();
            if (IsExpired(session, now))
            {
                Expire(session);
                return GameOperation.Missing();
            }

            session.LastAccessedAt = now;
            return revision.HasValue && revision.Value != session.Revision
                ? GameOperation.Conflict("stale-revision", "This game has changed. Retrieve the current revision and try again.")
                : operation(session);
        }
        finally
        {
            session.LastAccessedAt = clock.GetUtcNow();
            session.Gate.Release();
        }
    }

    private bool IsExpired(GameSession session, DateTimeOffset now) => now - session.LastAccessedAt >= options.Value.IdleTimeout;

    // The caller holds the session gate. Waiting requests see the tombstone even if they already found the entry.
    private void Remove(GameSession session)
    {
        session.Removed = true;
        sessions.TryRemove(session.Id, out _);
        availableSlots.Release();
    }

    private void Expire(GameSession session)
    {
        Remove(session);
        logger.LogInformation("Expired an inactive game session");
    }
}
