using Microsoft.AspNetCore.Authorization;

namespace TrainingHub.Shared.Catalog.Api.Authorization;

/// <summary>
/// Requires that the caller own the training the route names.
/// </summary>
public sealed class TrainingOwnerRequirement : IAuthorizationRequirement;
