using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Confirm;

/// <summary>Refuses a <see cref="ConfirmMakeUpCommand"/> whose identifiers are empty.</summary>
public sealed class ConfirmMakeUpCommandValidator : AbstractValidator<ConfirmMakeUpCommand>
{
    /// <summary>Declares the rules.</summary>
    public ConfirmMakeUpCommandValidator()
    {
        RuleFor(command => command.MakeUpId).NotEmpty();
    }
}
