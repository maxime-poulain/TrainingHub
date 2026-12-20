using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;

/// <summary>Requests a whole-session onsite place.</summary>
public sealed class JoinWaitingListCommand : ICommand<Result>
{
    /// <summary>The TrainingSessionId from the route.</summary>
    public Guid TrainingSessionId { get; init; }
}
