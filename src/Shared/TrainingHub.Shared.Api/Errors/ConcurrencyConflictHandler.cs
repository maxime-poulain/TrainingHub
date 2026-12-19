using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using TrainingHub.Shared.Api.Contracts.Errors;
using TrainingHub.Shared.Api.Http;
using TrainingHub.Shared.Common;
using TrainingHub.Shared.Common.Errors;

namespace TrainingHub.Shared.Api.Errors;

/// <summary>
/// Answers a competing commit that reached the HTTP boundary without a version precondition.
/// </summary>
/// <remarks>
/// Conditional edits already turn a stale version into a failed result and answer 412, including
/// a race at save time. An unsolicited If-Match header cannot make a publish or delete conditional.
/// Keep the provider's message out of the response.
/// </remarks>
public sealed class ConcurrencyConflictHandler : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (exception is not ConcurrencyConflictException)
        {
            return false;
        }

        var problem = ProblemResultExtensions.CreateProblem(httpContext, StatusCodes.Status409Conflict,
        [
            new ErrorHttpResponse
            {
                ErrorCode = ErrorCodes.ConcurrencyConflict.Value,
                ErrorMessage = "Another request changed the resource. Reload it before trying again."
            }
        ]);

        httpContext.Response.StatusCode = StatusCodes.Status409Conflict;
        await httpContext.Response.WriteAsJsonAsync(
            problem, options: null, contentType: "application/problem+json", cancellationToken: cancellationToken);
        return true;
    }
}
