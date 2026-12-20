using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Attendance;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetSessionEvaluations;

/// <summary>
/// Reads the evaluation register of one session, and only if the caller is its trainer
/// (ADR 0167).
/// </summary>
public sealed class GetEvaluationsByTrainingSessionIdQuery : IQuery<SessionEvaluationsDto?>
{
    /// <summary>The session.</summary>
    public Guid TrainingSessionId { get; init; }
}
