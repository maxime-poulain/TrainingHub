using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;

/// <summary>Requires nonempty route identifiers.</summary>
public sealed class JoinWaitingListCommandValidator : AbstractValidator<JoinWaitingListCommand>
{
    /// <summary>Declares identifier rules.</summary>
    public JoinWaitingListCommandValidator()
    {
        RuleFor(request => request.TrainingSessionId).NotEmpty();
    }
}
