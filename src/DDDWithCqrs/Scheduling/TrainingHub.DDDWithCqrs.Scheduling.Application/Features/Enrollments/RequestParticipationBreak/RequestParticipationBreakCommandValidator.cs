using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;

/// <summary>
/// Refuses a <see cref="RequestParticipationBreakCommand"/> that names no enrollment, no occurrence to miss or no return.
/// </summary>
public sealed class RequestParticipationBreakCommandValidator : AbstractValidator<RequestParticipationBreakCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RequestParticipationBreakCommandValidator()
    {
        RuleFor(command => command.EnrollmentId).NotEmpty();
        RuleFor(command => command.RequestedBreak).Must(asked =>
            asked?.Occurrences is { Count: > 0 } occurrences
            && occurrences.Append(asked.ReturnOccurrence)
                .All(occurrence => occurrence is not null && occurrence.TrainingOccurrenceId != Guid.Empty));
    }
}
