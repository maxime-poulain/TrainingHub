using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authorization.Policy;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace TrainingHub.Shared.Api.Authorization;

/// <summary>
/// Answers a refused <see cref="IOwnershipRequirement"/> as <c>404 Not Found</c>, in the Problem
/// Details every other failure leaves as, and leaves every other outcome to the framework
/// (ADR 0152).
/// </summary>
/// <remarks>
/// Only a refusal on ownership is concealed. A caller who is not signed in still meets a
/// <c>401</c>, and one whose account a policy refuses, such as a suspended trainer at a write
/// (ADR 0053), still meets a <c>403</c>: those refusals speak about the caller, not about what the
/// route names. When both fail at once, the forbidden answer wins, since it reveals nothing about
/// the resource either.
/// </remarks>
public sealed class OwnershipConcealingResultHandler(IProblemDetailsService problemDetailsService)
    : IAuthorizationMiddlewareResultHandler
{
    private readonly AuthorizationMiddlewareResultHandler _framework = new();

    /// <inheritdoc />
    public async Task HandleAsync(
        RequestDelegate next,
        HttpContext context,
        AuthorizationPolicy policy,
        PolicyAuthorizationResult authorizeResult)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(authorizeResult);

        if (authorizeResult.Forbidden
            && authorizeResult.AuthorizationFailure is { } failure
            && failure.FailedRequirements.Any()
            && failure.FailedRequirements.All(requirement => requirement is IOwnershipRequirement))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await problemDetailsService.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context,
                ProblemDetails = new ProblemDetails { Status = StatusCodes.Status404NotFound }
            });

            return;
        }

        await _framework.HandleAsync(next, context, policy, authorizeResult);
    }
}
