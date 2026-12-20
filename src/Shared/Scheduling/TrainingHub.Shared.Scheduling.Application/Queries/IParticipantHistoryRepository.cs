using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Application.Queries;

/// <summary>Reads enrollment evidence without loading a session or its roster.</summary>
public interface IParticipantHistoryRepository
{
    /// <summary>Which namesakes have a retained enrollment, whatever its status.</summary>
    Task<IReadOnlyCollection<UserId>> FindEnrolledAsync(
        IReadOnlyCollection<UserId> participants, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Latest eligible assessment per occurrence, newest occurrence first.</summary>
    IAsyncEnumerable<ParticipantAssessment> GetAssessmentsAsync(
        UserId participant, DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>One assessment and the keys needed to resolve its author and subject.</summary>
public sealed class ParticipantAssessment
{
    /// <summary>The trainer responsible for this occurrence.</summary>
    public required TrainerId TrainerId { get; init; }

    /// <summary>The training whose title appears in the history.</summary>
    public required TrainingId TrainingId { get; init; }

    /// <summary>Last eligible revision in write order.</summary>
    public required OccurrenceEvaluation Evaluation { get; init; }

    /// <summary>Whether the evaluation window is still open.</summary>
    public required bool IsProvisional { get; init; }
}
