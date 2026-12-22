using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Refuse;

/// <summary>Refuses a <see cref="RefuseMakeUpCommand"/> whose identifiers are empty.</summary>
public sealed class RefuseMakeUpCommandValidator : AbstractValidator<RefuseMakeUpCommand>
{
    /// <summary>Declares the rules.</summary>
    public RefuseMakeUpCommandValidator()
    {
        RuleFor(command => command.MakeUpId).NotEmpty();
    }
}
