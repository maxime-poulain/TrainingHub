using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Queries;

/// <summary>Say once, for both stacks, whose enrollments an attendance sheet and the evaluations name.</summary>
public static class SessionParticipants
{
    /// <summary>
    /// The enrollments that held a seat in the session, including those that ended after it began.
    /// Leaving, a cancellation or an exclusion never changes earlier attendance or evaluations
    /// (ENR-44, ATT-01, EVA-03).
    /// </summary>
    /// <remarks>
    /// The retention filter of <see cref="EnrollmentVisibility"/> does not apply here: the sheet and
    /// the evaluations follow their own deadlines.
    /// </remarks>
    /// <param name="context">The Scheduling context to read.</param>
    /// <param name="trainingSessionId">The session whose participants are read.</param>
    /// <returns>A query the caller tracks or not, as it needs.</returns>
    public static IQueryable<Enrollment> ParticipantsOf(this SchedulingDbContext context, TrainingSessionId trainingSessionId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Enrollments
            .Where(enrollment => enrollment.TrainingSessionId == trainingSessionId
                                 && (enrollment.Status == EnrollmentStatus.Confirmed
                                     || enrollment.Status == EnrollmentStatus.Left
                                     || enrollment.Status == EnrollmentStatus.Canceled
                                     || enrollment.Status == EnrollmentStatus.Excluded));
    }
}
