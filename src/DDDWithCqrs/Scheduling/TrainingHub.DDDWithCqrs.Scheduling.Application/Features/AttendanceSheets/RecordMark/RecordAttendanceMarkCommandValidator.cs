using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordMark;

/// <summary>
/// Refuses a <see cref="RecordAttendanceMarkCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Nothing about the mark: the contract declares it present, and which marks exist is the domain's to say (ADR 0043).
/// </remarks>
public sealed class RecordAttendanceMarkCommandValidator : AbstractValidator<RecordAttendanceMarkCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public RecordAttendanceMarkCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
