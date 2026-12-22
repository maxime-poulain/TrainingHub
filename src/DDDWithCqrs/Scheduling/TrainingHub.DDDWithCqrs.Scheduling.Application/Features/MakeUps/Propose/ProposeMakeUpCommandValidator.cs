using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.MakeUps.Propose;

/// <summary>Refuses a <see cref="ProposeMakeUpCommand"/> whose identifiers are empty.</summary>
public sealed class ProposeMakeUpCommandValidator : AbstractValidator<ProposeMakeUpCommand>
{
    /// <summary>Declares the rules.</summary>
    public ProposeMakeUpCommandValidator()
    {
        RuleFor(command => command.MakeUpId).NotEmpty();
        RuleFor(command => command.Host.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Host.TrainingOccurrenceId).NotEmpty();
    }
}
