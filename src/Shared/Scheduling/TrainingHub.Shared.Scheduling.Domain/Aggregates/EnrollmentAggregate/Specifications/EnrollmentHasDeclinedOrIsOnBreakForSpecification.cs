using System.Linq.Expressions;
using TrainingHub.Shared.Common.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;

/// <summary>
/// A participant is not expected to attend an occurrence they declined or miss on an approved
/// break (ADRs 0196 and 0199).
/// </summary>
/// <remarks>
/// This rule concerns the two occurrence-specific decisions recorded on the enrollment, not whether
/// the enrollment is active, the occurrence still exists or its session was held. Each behavior
/// checks those facts separately. A break stops expecting attendance but keeps the seat.
/// </remarks>
public sealed class EnrollmentHasDeclinedOrIsOnBreakForSpecification : Specification<Enrollment>
{
    /// <summary>States the rule for one occurrence.</summary>
    /// <param name="occurrenceId">The occurrence whose expected attendance is in question.</param>
    public EnrollmentHasDeclinedOrIsOnBreakForSpecification(TrainingOccurrenceId occurrenceId) : base(Rule(occurrenceId))
    {
    }

    private static Expression<Func<Enrollment, bool>> Rule(TrainingOccurrenceId occurrenceId)
    {
        ArgumentNullException.ThrowIfNull(occurrenceId);

        return enrollment => enrollment.HasDeclined(occurrenceId) || enrollment.IsOnBreakFor(occurrenceId);
    }
}
