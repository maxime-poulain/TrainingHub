using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.RecordObservation;

/// <summary>Reject empty identifiers. The sheet checks the text after ownership is known.</summary>
public sealed class RecordAttendanceObservationCommandValidator : AbstractValidator<RecordAttendanceObservationCommand>
{
    /// <summary>Require the session, occurrence and enrollment.</summary>
    public RecordAttendanceObservationCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
        RuleFor(command => command.EnrollmentId).NotEmpty();
    }
}
