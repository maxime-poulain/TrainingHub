using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// The breaks a participant takes from a session (ADR 0199).
/// </summary>
public static class Breaks
{
    /// <summary>
    /// Asks to miss one class and return for a later one, and has the session's trainer approve it.
    /// </summary>
    /// <param name="session">The session of the enrollment.</param>
    /// <param name="enrollment">The participant's enrollment.</param>
    /// <param name="missed">The position of the class missed, the earliest being 0.</param>
    /// <param name="back">The position of the class to come back for.</param>
    /// <returns>What the domain answered.</returns>
    public static Result Take(TrainingSession session, Enrollment enrollment, int missed, int back)
    {
        ArgumentNullException.ThrowIfNull(session);
        BreakOccurrence[] shown =
        [
            .. session.Occurrences.OrderBy(day => day.Schedule.StartsAt)
                .Select(day => BreakOccurrence.Create(day.Id, day.Schedule.StartsAt).ShouldBeSuccess())
        ];

        return EnrollmentDomainService.RequestBreak(session, enrollment, [shown[missed]], shown[back], Moments.Now)
            .Bind(() => EnrollmentDomainService.DecideBreak(
                session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now));
    }
}
