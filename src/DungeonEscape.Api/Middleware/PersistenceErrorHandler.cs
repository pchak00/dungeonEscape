using Microsoft.AspNetCore.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace DungeonEscape.Api.Middleware;

internal sealed class PersistenceErrorHandler(ILogger<PersistenceErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not (DbUpdateException or SqliteException))
        {
            return false;
        }

        logger.LogError("Game database operation failed ({FailureType})", exception.GetType().Name);
        await Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
            detail: "The game database is unavailable. Refresh the game state before trying another action.",
            extensions: new Dictionary<string, object?> { ["code"] = "persistence-unavailable" }).ExecuteAsync(context);
        return true;
    }
}
