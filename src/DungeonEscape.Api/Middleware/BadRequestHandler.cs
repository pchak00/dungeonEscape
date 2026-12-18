using Microsoft.AspNetCore.Diagnostics;

namespace DungeonEscape.Api.Middleware;

internal sealed class BadRequestHandler : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not BadHttpRequestException badRequest)
        {
            return false;
        }

        await InvalidRequest(badRequest.StatusCode).ExecuteAsync(context);
        return true;
    }

    internal static IResult InvalidRequest(int statusCode)
    {
        string detail = statusCode switch
        {
            StatusCodes.Status413PayloadTooLarge => "The request body is too large.",
            StatusCodes.Status415UnsupportedMediaType => "Send the request body as application/json.",
            _ => "Check the JSON body and request parameters."
        };
        return Results.Problem(statusCode: statusCode, detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = "invalid-request" });
    }
}
