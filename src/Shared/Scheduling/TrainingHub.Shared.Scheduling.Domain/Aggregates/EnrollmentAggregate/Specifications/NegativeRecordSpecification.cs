using TrainingHub.Shared.Common.Specifications;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;

/// <summary>One eligible entry from another session, as seen at enrollment and at delivery.</summary>
public interface IAssessmentForAlert
{
    /// <summary>A retained refusal that already existed when the participant enrolled.</summary>
    ConductMotive? Refusal { get; }

    /// <summary>An effective exclusion that already existed at enrollment and is still visible.</summary>
    bool IsExclusion { get; }

    /// <summary>The latest eligible revision when the participant enrolled.</summary>
    OccurrenceEvaluation? EvaluationAtEnrollment { get; }

    /// <summary>The latest eligible revision now, even while provisional.</summary>
    OccurrenceEvaluation? Evaluation { get; }
}

/// <summary>A refusal counts once, as does an evaluation negative both at enrollment and at delivery (ENR-39).</summary>
public sealed class NegativeRecordSpecification : Specification<IAssessmentForAlert>
{
    /// <summary>A later revision can remove a warning, but cannot create one retroactively.</summary>
    public NegativeRecordSpecification() : base(entry => entry.IsExclusion || entry.Refusal != null
        || (entry.EvaluationAtEnrollment != null && entry.EvaluationAtEnrollment.IsNegative
            && entry.Evaluation != null && entry.Evaluation.IsNegative))
    {
    }
}
