using Microsoft.Extensions.Options;

namespace DungeonEscape.Api.Services;

internal sealed class SessionExpiryService(GameSessionManager sessions, TimeProvider clock, IOptions<GameSessionOptions> options)
    : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Value.SweepInterval, clock);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            sessions.ExpireInactive();
        }
    }
}
