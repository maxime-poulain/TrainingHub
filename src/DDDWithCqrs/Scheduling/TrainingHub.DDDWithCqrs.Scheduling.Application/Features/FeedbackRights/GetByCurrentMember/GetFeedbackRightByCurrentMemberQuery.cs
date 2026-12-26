using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Scheduling.Application.Dtos.Feedback;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.FeedbackRights.GetByCurrentMember;

/// <summary>
/// Reads the caller's own right to answer surveys: their active warnings, and until when it is suspended (ADR 0225).
/// </summary>
public sealed class GetFeedbackRightByCurrentMemberQuery : IQuery<FeedbackRightDto>;
