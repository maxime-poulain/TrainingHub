using TrainingHub.Shared.Api.Authorization;

namespace TrainingHub.Shared.Catalog.Api.Authorization;

/// <summary>
/// Requires that the caller own the training the route names; somebody else's is answered as not
/// found (ADR 0152).
/// </summary>
public sealed class TrainingOwnerRequirement : IOwnershipRequirement;
