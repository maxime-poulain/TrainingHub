using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Cancel;

/// <summary>Refuses a <see cref="CancelMakeUpCommand"/> whose identifiers are empty.</summary>
public sealed class CancelMakeUpCommandValidator : AbstractValidator<CancelMakeUpCommand>
{
    /// <summary>Declares the rules.</summary>
    public CancelMakeUpCommandValidator()
    {
        RuleFor(command => command.MakeUpId).NotEmpty();
    }
}
