using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.Specifications;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads enrollment evidence without loading a session or its roster.</summary>
public interface IParticipantHistoryRepository
{
    /// <summary>Which namesakes have a retained enrollment, whatever its status.</summary>
    Task<IReadOnlyCollection<UserId>> FindEnrolledAsync(
        IReadOnlyCollection<UserId> participants, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Latest eligible evaluation per occurrence and retained refusals, newest first.</summary>
    IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        UserId participant, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>One assessment and the keys needed to resolve its author and subject.</summary>
public sealed class ParticipantAssessment : IAssessmentForAlert
{
    /// <summary>The trainer who evaluated the participant or refused the enrollment.</summary>
    public required TrainerId TrainerId { get; init; }

    /// <summary>The training whose title appears in the history.</summary>
    public required TrainingId TrainingId { get; init; }

    /// <summary>Last eligible revision in write order.</summary>
    public OccurrenceEvaluation? Evaluation { get; init; }

    /// <summary>Prior revision for the enrollment alert only. History pages never request it.</summary>
    public OccurrenceEvaluation? EvaluationAtEnrollment { get; init; }

    /// <summary>The refusal decision, when the entry records a refused enrollment.</summary>
    public ConductMotive? Refusal { get; init; }

    /// <summary>When the author saved the grade or refused the enrollment.</summary>
    public required DateTimeOffset RecordedAt { get; init; }

    /// <summary>A current exclusion, without the motive, document or private observations.</summary>
    public bool IsExclusion { get; init; }

    /// <summary>Whether the evaluation window is still open.</summary>
    public required bool IsProvisional { get; init; }
}
