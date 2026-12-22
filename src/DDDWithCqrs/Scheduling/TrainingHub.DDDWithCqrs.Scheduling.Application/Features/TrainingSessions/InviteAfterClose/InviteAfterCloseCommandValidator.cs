using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;

/// <summary>Reject empty identifiers before loading a session.</summary>
public sealed class InviteAfterCloseCommandValidator : AbstractValidator<InviteAfterCloseCommand>
{
    /// <summary>Declare the message rules.</summary>
    public InviteAfterCloseCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.MemberId).NotEqual(Guid.Empty);
    }
}
