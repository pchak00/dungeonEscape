using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace DungeonEscape.Api.Services;

internal sealed class SessionExpiryService(GameSessionManager sessions, TimeProvider clock, IOptions<GameSessionOptions> options,
    ILogger<SessionExpiryService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.SweepInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await sessions.ExpireInactiveAsync(stoppingToken);
            }
            catch (Exception error) when (error is DbUpdateException or SqliteException)
            {
                logger.LogWarning("Session expiration could not access the database ({FailureType})", error.GetType().Name);
            }
        }
    }
}
