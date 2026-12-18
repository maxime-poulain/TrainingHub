using Microsoft.AspNetCore.Authorization;

namespace TrainingHub.Shared.Api.Authorization;

/// <summary>
/// A requirement that the caller own what the route names, whose refusal is answered as not found
/// rather than forbidden (ADR 0152).
/// </summary>
/// <remarks>
/// A <c>403</c> tells a caller that the identifier names something, and that it is somebody else's.
/// A <c>404</c> tells them only that nothing of theirs has it, which is what they asked, and what a
/// read of the same address already answers. <see cref="OwnershipConcealingResultHandler"/> reads
/// this marker on a failed requirement; a requirement that does not carry it is refused as the
/// framework refuses it.
/// </remarks>
public interface IOwnershipRequirement : IAuthorizationRequirement;
