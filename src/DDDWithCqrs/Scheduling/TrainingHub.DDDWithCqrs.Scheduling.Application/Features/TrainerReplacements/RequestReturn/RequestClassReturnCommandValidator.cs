using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.RequestReturn;

/// <summary>Require the session, the class and the time the trainer was shown.</summary>
public sealed class RequestClassReturnCommandValidator : AbstractValidator<RequestClassReturnCommand>
{
    /// <summary>Reject an unidentified class.</summary>
    public RequestClassReturnCommandValidator()
    {
        RuleFor(command => command.Class.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Class.OccurrenceId).NotEmpty();
        RuleFor(command => command.Class.ExpectedStart).NotEmpty();
    }
}
