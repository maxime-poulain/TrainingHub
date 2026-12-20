using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.Propose;

/// <summary>Require identifiers before loading a session.</summary>
public sealed class ProposeTrainerReplacementCommandValidator : AbstractValidator<ProposeTrainerReplacementCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public ProposeTrainerReplacementCommandValidator()
    {
        RuleFor(command => command.Proposal.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Proposal.CandidateId).NotEqual(Guid.Empty);
        RuleFor(command => command.Proposal.OccurrenceIds).NotEmpty();
    }
}
