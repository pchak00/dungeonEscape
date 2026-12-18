using Microsoft.AspNetCore.Diagnostics;

namespace DungeonEscape.Api.Middleware;

internal sealed class UnhandledRequestErrorHandler(ILogger<UnhandledRequestErrorHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        // Do not log the exception message or request path. Integration exceptions can include request input.
        logger.LogError("Unhandled game request failed ({FailureType}); trace {TraceId}",
            exception.GetType().Name, context.TraceIdentifier);
        await Results.Problem(statusCode: StatusCodes.Status500InternalServerError,
            detail: "The request could not be completed. Refresh the game state before trying another action.")
            .ExecuteAsync(context);
        return true;
    }
}
