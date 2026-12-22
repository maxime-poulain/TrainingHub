using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The practical needs a participant shares.
/// </summary>
public static class Accommodations
{
    /// <summary>
    /// Asks for step-free access, agreed to at the instant given.
    /// </summary>
    /// <param name="session">The session of the enrollment.</param>
    /// <param name="enrollment">The participant's enrollment.</param>
    /// <param name="at">When the participant agrees, <see cref="Moments.Now"/> when omitted.</param>
    /// <returns>What the enrollment answered.</returns>
    public static Result Ask(TrainingSession session, Enrollment enrollment, DateTimeOffset? at = null)
    {
        ArgumentNullException.ThrowIfNull(enrollment);
        var now = at ?? Moments.Now;

        return AccommodationConsent.Create(true, now)
            .Bind(consent => AccommodationRequest.Create([AccommodationNeed.StepFreeAccess], consent))
            .Match(request => enrollment.RequestAccommodations(session, request, now), Result.Failure);
    }
}
