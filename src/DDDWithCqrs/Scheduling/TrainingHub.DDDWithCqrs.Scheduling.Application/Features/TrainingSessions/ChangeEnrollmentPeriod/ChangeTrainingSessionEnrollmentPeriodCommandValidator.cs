using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.ChangeEnrollmentPeriod;

/// <summary>
/// Refuses a <see cref="ChangeTrainingSessionEnrollmentPeriodCommand"/> whose identifier is empty.
/// </summary>
/// <remarks>
/// Only the identifier is a question about the message. Whether the two days and the two times make a period is the domain's to say, and it says
/// it with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class ChangeTrainingSessionEnrollmentPeriodCommandValidator : AbstractValidator<ChangeTrainingSessionEnrollmentPeriodCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeTrainingSessionEnrollmentPeriodCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
