namespace BikeRental.Application;

/// <summary>The outcome of an application service call.</summary>
public enum ResultStatus
{
    Ok,
    NotFound,
    Conflict,
    Invalid,
}

/// <summary>Outcome of an application service call. Endpoints map the status to an HTTP response.</summary>
public sealed record ServiceResult<T>(ResultStatus Status, T? Value, string? Error)
{
    public static ServiceResult<T> Ok(T value) => new(ResultStatus.Ok, value, null);
    public static ServiceResult<T> NotFound(string error) => new(ResultStatus.NotFound, default, error);
    public static ServiceResult<T> Conflict(string error) => new(ResultStatus.Conflict, default, error);
    public static ServiceResult<T> Invalid(string error) => new(ResultStatus.Invalid, default, error);
}
