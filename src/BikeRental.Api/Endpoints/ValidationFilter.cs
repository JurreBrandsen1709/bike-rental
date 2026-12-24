using System.ComponentModel.DataAnnotations;

namespace BikeRental.Api.Endpoints;

/// <summary>
/// Validates a request body against its DataAnnotations and answers 400 with a ValidationProblem when it is invalid,
/// before the endpoint runs (ADR 0005).
/// </summary>
internal sealed class ValidationFilter<TRequest> : IEndpointFilter
    where TRequest : class
{
    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        // Without a body there is nothing to validate; the framework answers 400 for the missing body itself.
        if (context.Arguments.OfType<TRequest>().SingleOrDefault() is not { } request)
        {
            return await next(context);
        }

        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true))
        {
            return await next(context);
        }

        var errors = results
            .SelectMany(result => result.MemberNames.Select(member => (Member: member, Message: result.ErrorMessage ?? "The value is invalid.")))
            .GroupBy(error => error.Member)
            .ToDictionary(group => group.Key, group => group.Select(error => error.Message).ToArray());
        return TypedResults.ValidationProblem(errors);
    }
}

/// <summary>Adds request validation to an endpoint.</summary>
internal static class ValidationFilterExtensions
{
    /// <summary>Validates the <typeparamref name="TRequest"/> body of this endpoint; see <see cref="ValidationFilter{TRequest}"/>.</summary>
    internal static RouteHandlerBuilder WithValidation<TRequest>(this RouteHandlerBuilder builder)
        where TRequest : class =>
        builder.AddEndpointFilter<ValidationFilter<TRequest>>().ProducesValidationProblem();
}
