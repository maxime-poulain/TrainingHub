using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ChangeSeat;

/// <summary>
/// Refuses a <see cref="ChangeEnrollmentSeatCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Nothing about the seat: the contract declares it present, and which seats exist is the domain's
/// to say (ADR 0043).
/// </remarks>
public sealed class ChangeEnrollmentSeatCommandValidator : AbstractValidator<ChangeEnrollmentSeatCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public ChangeEnrollmentSeatCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
