using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackAnswers.GetByEnrollmentId;

/// <summary>
/// Reads back the answer an enrollment gave, and only if the caller is its participant.
/// </summary>
/// <param name="enrollmentId">The enrollment.</param>
public sealed class GetFeedbackAnswerByEnrollmentIdQuery(Guid enrollmentId) : IQuery<FeedbackAnswerDto?>
{
    /// <summary>The enrollment.</summary>
    public Guid EnrollmentId { get; } = enrollmentId;
}
