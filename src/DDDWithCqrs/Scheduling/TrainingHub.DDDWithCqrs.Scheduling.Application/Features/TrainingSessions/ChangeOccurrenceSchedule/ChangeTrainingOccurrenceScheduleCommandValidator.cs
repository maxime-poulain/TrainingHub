using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeOccurrenceSchedule;

/// <summary>
/// Refuses a <see cref="ChangeTrainingOccurrenceScheduleCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// The identifiers are the only question about the message. Whether the hours exist in Brussels,
/// and whether the occurrence may still move, are the domain's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class ChangeTrainingOccurrenceScheduleCommandValidator : AbstractValidator<ChangeTrainingOccurrenceScheduleCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeTrainingOccurrenceScheduleCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
