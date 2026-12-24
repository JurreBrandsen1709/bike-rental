using BikeRental.Application;
using Microsoft.AspNetCore.Http.HttpResults;

namespace BikeRental.Api.Endpoints;

/// <summary>Translates a <see cref="ServiceResult{T}"/> into an HTTP response (ADR 0002).</summary>
internal static class ResultMapping
{
    /// <summary>
    /// Returns <paramref name="onOk"/>'s result when the service succeeded, otherwise a ProblemDetails
    /// response with status 404, 409 or 400 and the service's error as its detail.
    /// Declare the problem statuses an endpoint can return with <c>.ProducesProblem(...)</c>,
    /// so the OpenAPI document shows them.
    /// </summary>
    internal static Results<TOk, ProblemHttpResult> ToHttp<T, TOk>(this ServiceResult<T> result, Func<T, TOk> onOk)
        where TOk : IResult => result.Status switch
        {
            ResultStatus.Ok => onOk(result.Value!),
            ResultStatus.NotFound => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status404NotFound),
            ResultStatus.Conflict => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status409Conflict),
            ResultStatus.Invalid => TypedResults.Problem(result.Error, statusCode: StatusCodes.Status400BadRequest),
            _ => throw new InvalidOperationException($"Unknown result status {result.Status}."),
        };
}
