using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using TrainingHub.Shared.Api.Authorization;

namespace TrainingHub.Shared.Api.Identity;

/// <summary>
/// Reads the current caller from the request's claims.
/// </summary>
public sealed class CurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    /// <summary>
    /// The identity account behind the request, read from the subject claim.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The request carries no subject claim. Every route that reaches this is behind
    /// authentication, so the absence of the claim is a configuration fault rather than a caller
    /// error, and it is raised rather than returned.
    /// </exception>
    public Guid UserId =>
        httpContextAccessor.HttpContext?.User.FindFirst(ClaimTypes.NameIdentifier)?.Value is { } userId
            ? Guid.Parse(userId)
            : throw new InvalidOperationException(
                "The request carries no subject claim, so there is no signed-in user to read.");

    /// <inheritdoc />
    public bool CanActForCenter =>
        httpContextAccessor.HttpContext?.User.IsInRole(IdentityRoles.Administrator) == true;

    /// <summary>
    /// Whether the caller is somebody's trainer: whether the request carries a <c>trainer_id</c>
    /// claim. A member's does not, and neither does an administrator's (ADR 0051, ADR 0126).
    /// </summary>
    public bool IsTrainer =>
        httpContextAccessor.HttpContext?.User.HasClaim(claim => claim.Type == TrainerClaims.TrainerId) == true;

    /// <summary>
    /// The trainer the caller is, read from the <c>trainer_id</c> claim.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// The request carries no <c>trainer_id</c> claim. Every route that reaches this is behind
    /// <see cref="Authorization.TrainerPolicy"/>, which refuses a caller who is nobody's trainer
    /// before an action runs, or has asked <see cref="IsTrainer"/> first, so the absence of the
    /// claim is a configuration fault rather than a caller error — a member or an administrator
    /// meets a <c>403</c>, not this.
    /// </exception>
    public Guid TrainerId =>
        httpContextAccessor.HttpContext?.User.FindFirst(TrainerClaims.TrainerId)?.Value is { } trainerId
            ? Guid.Parse(trainerId)
            : throw new InvalidOperationException(
                "The request carries no trainer_id claim, so there is no trainer to act as.");
}
