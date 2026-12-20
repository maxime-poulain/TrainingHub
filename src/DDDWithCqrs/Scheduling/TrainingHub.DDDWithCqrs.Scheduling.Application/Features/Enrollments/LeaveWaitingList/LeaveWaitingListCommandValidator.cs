using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;

/// <summary>Requires nonempty route identifiers.</summary>
public sealed class LeaveWaitingListCommandValidator : AbstractValidator<LeaveWaitingListCommand>
{
    /// <summary>Declares identifier rules.</summary>
    public LeaveWaitingListCommandValidator()
    {
        RuleFor(request => request.TrainingSessionId).NotEmpty();
        RuleFor(request => request.WaitingEntryId).NotEmpty();
    }
}
