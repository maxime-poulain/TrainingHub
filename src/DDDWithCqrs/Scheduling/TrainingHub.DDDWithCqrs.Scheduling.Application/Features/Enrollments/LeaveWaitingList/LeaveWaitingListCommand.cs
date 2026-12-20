using TrainingHub.Shared.CQS;
using TrainingHub.Shared.Common.Results;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;

/// <summary>Removes the caller’s request, declining any offer.</summary>
public sealed class LeaveWaitingListCommand : ICommand<Result>
{
    /// <summary>The TrainingSessionId from the route.</summary>
    public Guid TrainingSessionId { get; init; }
    /// <summary>The WaitingEntryId from the route.</summary>
    public Guid WaitingEntryId { get; init; }
}
