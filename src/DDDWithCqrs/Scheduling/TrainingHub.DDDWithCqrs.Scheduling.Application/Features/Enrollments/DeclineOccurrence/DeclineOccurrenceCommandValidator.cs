using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.DeclineOccurrence;

/// <summary>
/// Refuses a <see cref="DeclineOccurrenceCommand"/> that names no enrollment or no occurrence.
/// </summary>
public sealed class DeclineOccurrenceCommandValidator : AbstractValidator<DeclineOccurrenceCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DeclineOccurrenceCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
