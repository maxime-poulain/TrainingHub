using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.RescheduleOccurrence;

/// <summary>
/// Refuses a <see cref="RescheduleTrainingOccurrenceCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// The identifiers are the only question about the message. The hours, the reason, the note and
/// the notice a planned move owes are the domain's to judge, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class RescheduleTrainingOccurrenceCommandValidator : AbstractValidator<RescheduleTrainingOccurrenceCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RescheduleTrainingOccurrenceCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
