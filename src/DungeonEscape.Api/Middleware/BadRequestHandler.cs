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

        string detail = badRequest.StatusCode switch
        {
            StatusCodes.Status413PayloadTooLarge => "The request body is too large.",
            StatusCodes.Status415UnsupportedMediaType => "Send the request body as application/json.",
            _ => "Check the JSON body and request parameters."
        };
        await Results.Problem(statusCode: badRequest.StatusCode, detail: detail,
            extensions: new Dictionary<string, object?> { ["code"] = "invalid-request" }).ExecuteAsync(context);
        return true;
    }
}
