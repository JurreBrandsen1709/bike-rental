using BikeRental.Application;

namespace BikeRental.Api.Endpoints;

internal static class ResultMapping
{
    public static IResult ToHttp<T>(this ServiceResult<T> result, Func<T, IResult> onOk) => result.Status switch
    {
        ResultStatus.Ok => onOk(result.Value!),
        ResultStatus.NotFound => Results.NotFound(new ErrorResponse(result.Error!)),
        ResultStatus.Conflict => Results.Conflict(new ErrorResponse(result.Error!)),
        ResultStatus.Invalid => Results.BadRequest(new ErrorResponse(result.Error!)),
        _ => throw new InvalidOperationException($"Unknown result status {result.Status}."),
    };
}

public sealed record ErrorResponse(string Error);
