using DungeonEscape.Api.Contracts;

namespace DungeonEscape.Api.Services;

internal sealed record GameProblem(int Status, string Code, string Detail);

internal sealed record GameOperation(GameSnapshot? State = null, GameProblem? Problem = null, CompletedRunSummary[]? History = null)
{
    internal static GameOperation Invalid(string detail) =>
        new(Problem: new GameProblem(StatusCodes.Status400BadRequest, "invalid-request", detail));

    internal static GameOperation Conflict(string code, string detail) =>
        new(Problem: new GameProblem(StatusCodes.Status409Conflict, code, detail));

    internal static GameOperation Missing() => new(Problem: new GameProblem(
        StatusCodes.Status404NotFound, "game-not-found", "This game has expired or does not exist."));
}
