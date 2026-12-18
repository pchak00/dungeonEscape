using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text.Json;
using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Persistence;
using DungeonEscape.Core.Logic;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DungeonEscape.Api.Services;

internal sealed class GameSessionManager(GameEngineFactory factory, TimeProvider clock, IOptions<GameSessionOptions> options,
    IDbContextFactory<GameDbContext> databases, ILogger<GameSessionManager> logger)
{
    private const int TokenBytes = 32;
    private const int TokenLength = 43;
    private const string Base64UrlAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789-_";
    private readonly SessionGates gates = new(options.Value.MaximumSessions, options.Value.IdleTimeout, clock);

    internal async Task<GameOperation> CreateAsync(CreateGameRequest request, CancellationToken cancellationToken)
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

        byte[] capability = RandomNumberGenerator.GetBytes(TokenBytes);
        string token = Base64Url.EncodeToString(capability);
        string hash = Convert.ToHexString(SHA256.HashData(capability));
        if (gates.Acquire(hash) is not { } entry)
        {
            return AtCapacity();
        }

        bool committed = false;
        try
        {
            DungeonSelection selection = request.Dungeon!;
            PathfindingAlgorithm pathfinding = request.Pathfinding ?? PathfindingAlgorithm.Bfs;
            GameEngine engine = factory.Create(name, pathfinding);
            GameEngineFactory.StartDungeon(engine, selection);
            DateTime now = clock.GetUtcNow().UtcDateTime;
            var row = new GameSessionRow
            {
                Id = Guid.NewGuid(),
                TokenHash = hash,
                Mode = selection.Mode!.Value,
                Difficulty = selection.Difficulty,
                Pathfinding = pathfinding,
                CurrentRunId = Guid.NewGuid(),
                CreatedUtc = now
            };
            var session = new GameSession(token, engine, row, [], now);
            session.SaveSnapshot(now);

            await using GameDbContext database = await databases.CreateDbContextAsync(cancellationToken);
            database.GameSessions.Add(row);
            await database.SaveChangesAsync(cancellationToken);
            committed = true;
            logger.LogInformation("Created {DungeonMode} game using {PathfindingAlgorithm}", row.Mode, pathfinding);
            return new GameOperation(session.Snapshot());
        }
        finally
        {
            gates.Release(hash, entry, forget: !committed);
        }
    }

    internal Task<GameOperation> ReadAsync(string id, CancellationToken cancellationToken) =>
        AccessAsync(id, null, async (database, row, now) =>
        {
            if (Restore(id, row, now) is not { } session)
            {
                return UnavailableSnapshot();
            }

            if (!await TouchAsync(database, row.Id, now, cancellationToken))
            {
                return GameOperation.Missing();
            }

            if (now > row.LastAccessedUtc)
            {
                row.LastAccessedUtc = now;
            }
            return new GameOperation(session.Snapshot());
        }, cancellationToken);

    internal Task<GameOperation> MoveAsync(string id, MoveRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.Move(request.Direction), cancellationToken);

    internal Task<GameOperation> UsePowerUpAsync(string id, PowerUpRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.UsePowerUp(request), cancellationToken);

    internal Task<GameOperation> RestartAsync(string id, RestartRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.Restart(), cancellationToken);

    internal Task<GameOperation> NextDungeonAsync(string id, NextDungeonRequest request, CancellationToken cancellationToken) =>
        ChangeAsync(id, request.ExpectedRevision, session => session.NextDungeon(request.Dungeon), cancellationToken);

    internal Task<GameOperation> DeleteAsync(string id, long? revision, CancellationToken cancellationToken) =>
        revision is >= 0
            ? AccessAsync(id, revision, async (database, row, _) =>
            {
                database.GameSessions.Remove(row);
                await database.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Ended a game session");
                return new GameOperation();
            }, cancellationToken, forgetOnSuccess: true)
            : Task.FromResult(InvalidRevision());

    internal Task<GameOperation> ReadHistoryAsync(string id, int limit, int offset, CancellationToken cancellationToken) =>
        AccessAsync(id, null, async (database, row, now) =>
        {
            List<CompletedRunRow> runs = await database.CompletedRuns.AsNoTracking().Where(run => run.SessionId == row.Id)
                .OrderByDescending(run => run.CompletedUtc).ThenBy(run => run.RunId)
                .Skip(offset).Take(limit).ToListAsync(cancellationToken);
            return await TouchAsync(database, row.Id, now, cancellationToken)
                ? new GameOperation(History: runs.Select(CompletedRuns.Summarize).ToArray())
                : GameOperation.Missing();
        }, cancellationToken);

    internal async Task ExpireInactiveAsync(CancellationToken cancellationToken)
    {
        gates.EvictIdle();
        DateTime cutoff = clock.GetUtcNow().UtcDateTime - options.Value.DurableRetention;
        // Sample the cutoff before collecting leases. A newly admitted request checks
        // retention after acquiring its lease and cannot start work on an already expired row.
        string[] activeKeys = gates.ActiveKeys();
        await using GameDbContext database = await databases.CreateDbContextAsync(cancellationToken);
        int removed = await database.GameSessions
            .Where(row => row.LastAccessedUtc <= cutoff && !activeKeys.Contains(row.TokenHash))
            .ExecuteDeleteAsync(cancellationToken);
        if (removed > 0)
        {
            logger.LogInformation("Expired {SessionCount} durable game sessions", removed);
        }
    }

    private Task<GameOperation> ChangeAsync(string id, long? revision, Func<GameSession, GameOperation> change,
        CancellationToken cancellationToken) =>
        revision is >= 0
            ? AccessAsync(id, revision, async (database, row, now) =>
            {
                if (Restore(id, row, now) is not { } session)
                {
                    return UnavailableSnapshot();
                }

                GameOperation result = change(session);
                if (result.Problem is not null)
                {
                    return result;
                }

                session.SaveSnapshot(clock.GetUtcNow().UtcDateTime);
                if (session.CompletedRun is { } run)
                {
                    // Claim the expected revision before attempting to insert the unique run.
                    await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
                    await database.SaveChangesAsync(cancellationToken);
                    database.CompletedRuns.Add(run);
                    await database.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                }
                else
                {
                    await database.SaveChangesAsync(cancellationToken);
                }

                // The engine and context are request-local, so failed or ambiguous commits leave no cached mutation.
                return new GameOperation(session.Snapshot());
            }, cancellationToken)
            : Task.FromResult(InvalidRevision());

    private async Task<GameOperation> AccessAsync(string token, long? revision,
        Func<GameDbContext, GameSessionRow, DateTime, Task<GameOperation>> operation, CancellationToken cancellationToken,
        bool forgetOnSuccess = false)
    {
        if (HashToken(token) is not { } hash)
        {
            return GameOperation.Missing();
        }

        await using GameDbContext database = await databases.CreateDbContextAsync(cancellationToken);
        SessionGates.Entry? entry = gates.Acquire(hash, existingOnly: true);
        if (entry is null)
        {
            DateTime cutoff = clock.GetUtcNow().UtcDateTime - options.Value.DurableRetention;
            if (!await database.GameSessions.AnyAsync(row => row.TokenHash == hash && row.LastAccessedUtc > cutoff,
                cancellationToken))
            {
                return GameOperation.Missing();
            }

            entry = gates.Acquire(hash);
            if (entry is null)
            {
                return AtCapacity();
            }
        }

        bool entered = false;
        bool forget = false;
        try
        {
            await entry.Gate.WaitAsync(cancellationToken);
            entered = true;
            DateTime now = clock.GetUtcNow().UtcDateTime;
            DateTime cutoff = now - options.Value.DurableRetention;
            GameSessionRow? row = await database.GameSessions.SingleOrDefaultAsync(
                session => session.TokenHash == hash && session.LastAccessedUtc > cutoff, cancellationToken);
            if (row is null)
            {
                forget = true;
                return GameOperation.Missing();
            }

            if (revision.HasValue && revision.Value != row.Revision)
            {
                return StaleRevision();
            }

            GameOperation result = await operation(database, row, now);
            forget = (forgetOnSuccess && result.Problem is null) || result.Problem?.Status == StatusCodes.Status404NotFound;
            return result;
        }
        catch (DbUpdateConcurrencyException)
        {
            // A competing writer won after this request loaded its original revision.
            return StaleRevision();
        }
        finally
        {
            if (entered)
            {
                entry.Gate.Release();
            }
            gates.Release(hash, entry, forget);
        }
    }

    private async Task<bool> TouchAsync(GameDbContext database, Guid id, DateTime now, CancellationToken cancellationToken)
    {
        DateTime cutoff = now - options.Value.DurableRetention;
        return await database.GameSessions.Where(row => row.Id == id && row.LastAccessedUtc > cutoff)
            .ExecuteUpdateAsync(update => update.SetProperty(row => row.LastAccessedUtc,
                row => row.LastAccessedUtc < now ? now : row.LastAccessedUtc), cancellationToken) == 1;
    }

    private GameSession? Restore(string token, GameSessionRow row, DateTime now)
    {
        try
        {
            var (state, events) = SessionSnapshot.Read(row);
            return new GameSession(token, factory.Restore(state, row), row, events, now);
        }
        catch (Exception error) when (error is JsonException or ArgumentException or InvalidOperationException)
        {
            logger.LogWarning("Unable to restore a game snapshot with schema version {SnapshotVersion}", row.SnapshotVersion);
            return null;
        }
    }

    private static string? HashToken(string token)
    {
        // A 32-byte token ends with two unused bits. Reject aliases before decoding.
        if (token.Length != TokenLength || (Base64UrlAlphabet.IndexOf(token[^1]) & 3) != 0
            || token.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not ('-' or '_')))
        {
            return null;
        }

        Span<byte> bytes = stackalloc byte[TokenBytes];
        return Base64Url.TryDecodeFromChars(token, bytes, out int written) && written == TokenBytes
            ? Convert.ToHexString(SHA256.HashData(bytes)) : null;
    }

    private static GameOperation AtCapacity() => new(Problem: new GameProblem(StatusCodes.Status503ServiceUnavailable,
        "session-capacity", "The game server is full. Try again later."));

    private static GameOperation InvalidRevision() => GameOperation.Invalid("Supply a non-negative expectedRevision.");

    private static GameOperation StaleRevision() =>
        GameOperation.Conflict("stale-revision", "This game has changed. Retrieve the current revision and try again.");

    private static GameOperation UnavailableSnapshot() =>
        GameOperation.Conflict("snapshot-unavailable", "This saved game cannot be restored. Its data has been retained.");
}
