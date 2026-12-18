using DungeonEscape.Api.Contracts;
using DungeonEscape.Api.Services;

namespace DungeonEscape.Api.Endpoints;

internal static class GameEndpoints
{
    internal static void MapGames(this IEndpointRouteBuilder app)
    {
        RouteGroupBuilder group = app.MapGroup("/api/games").WithTags("Game sessions");

        group.MapPost("", async (CreateGameRequest request, GameSessionManager sessions, CancellationToken cancellationToken) =>
        {
            GameOperation operation = await sessions.CreateAsync(request, cancellationToken);
            return operation.State is { } state
                ? Results.Created($"/api/games/{state.GameId}", state)
                : ToResult(operation);
        }).WithName("CreateGame")
            .Produces<GameSnapshot>(StatusCodes.Status201Created).ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapGet("/{gameId}", async (string gameId, GameSessionManager sessions, CancellationToken cancellationToken) =>
            ToResult(await sessions.ReadAsync(gameId, cancellationToken)))
            .WithName("GetGame").Produces<GameSnapshot>().ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable);

        group.MapPost("/{gameId}/move", async (string gameId, MoveRequest request, GameSessionManager sessions,
            CancellationToken cancellationToken) => ToResult(await sessions.MoveAsync(gameId, request, cancellationToken)))
            .WithName("MovePlayer").WithActionResponses();

        group.MapPost("/{gameId}/powerups", async (string gameId, PowerUpRequest request, GameSessionManager sessions,
            CancellationToken cancellationToken) => ToResult(await sessions.UsePowerUpAsync(gameId, request, cancellationToken)))
            .WithName("UsePowerUp").WithActionResponses();

        group.MapPost("/{gameId}/restart", async (string gameId, RestartRequest request, GameSessionManager sessions,
            CancellationToken cancellationToken) => ToResult(await sessions.RestartAsync(gameId, request, cancellationToken)))
            .WithName("RestartGame").WithActionResponses();

        group.MapPost("/{gameId}/next-dungeon", async (string gameId, NextDungeonRequest request, GameSessionManager sessions,
            CancellationToken cancellationToken) => ToResult(await sessions.NextDungeonAsync(gameId, request, cancellationToken)))
            .WithName("StartNextDungeon").WithActionResponses();

        group.MapDelete("/{gameId}", async (string gameId, long? expectedRevision, GameSessionManager sessions,
            CancellationToken cancellationToken) => ToResult(await sessions.DeleteAsync(gameId, expectedRevision, cancellationToken)))
            .WithName("DeleteGame").Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest).ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable);
    }

    private static RouteHandlerBuilder WithActionResponses(this RouteHandlerBuilder endpoint) =>
        endpoint.Produces<GameSnapshot>().ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status404NotFound).ProducesProblem(StatusCodes.Status409Conflict).ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    internal static IResult ToResult(GameOperation operation)
    {
        if (operation.Problem is { } problem)
        {
            return Results.Problem(statusCode: problem.Status, detail: problem.Detail,
                extensions: new Dictionary<string, object?> { ["code"] = problem.Code });
        }

        return operation.State is { } state ? Results.Ok(state) : Results.NoContent();
    }
}
