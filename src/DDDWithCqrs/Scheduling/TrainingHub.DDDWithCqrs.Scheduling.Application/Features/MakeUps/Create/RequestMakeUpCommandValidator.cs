using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Create;

/// <summary>Refuses a <see cref="RequestMakeUpCommand"/> whose identifiers are empty.</summary>
public sealed class RequestMakeUpCommandValidator : AbstractValidator<RequestMakeUpCommand>
{
    /// <summary>Declares the rules.</summary>
    public RequestMakeUpCommandValidator()
    {
        RuleFor(command => command.MakeUpId).NotEmpty();
        RuleFor(command => command.Request.EnrollmentId).NotEmpty();
        RuleFor(command => command.Request.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.Request.WishedClass!.TrainingSessionId).NotEmpty().When(command => command.Request.WishedClass is not null);
        RuleFor(command => command.Request.WishedClass!.TrainingOccurrenceId).NotEmpty().When(command => command.Request.WishedClass is not null);
    }
}
