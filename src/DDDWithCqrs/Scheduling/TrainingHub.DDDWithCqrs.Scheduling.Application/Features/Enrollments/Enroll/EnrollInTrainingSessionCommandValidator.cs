using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;

/// <summary>
/// Refuses an <see cref="EnrollInTrainingSessionCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Nothing about the seat: the contract declares it present, and which seats exist is the domain's
/// to say (ADR 0043).
/// </remarks>
public sealed class EnrollInTrainingSessionCommandValidator : AbstractValidator<EnrollInTrainingSessionCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public EnrollInTrainingSessionCommandValidator()
    {
        RuleFor(command => command.WaitingEntryId).NotEmpty().When(command => command.WaitingEntryId.HasValue);
        RuleFor(command => command.EnrollmentId).NotEmpty();
        RuleFor(command => command.TransferFromEnrollmentId).NotEqual(Guid.Empty);
        RuleFor(command => command.TrainingSessionId).NotEmpty();
    }
}
