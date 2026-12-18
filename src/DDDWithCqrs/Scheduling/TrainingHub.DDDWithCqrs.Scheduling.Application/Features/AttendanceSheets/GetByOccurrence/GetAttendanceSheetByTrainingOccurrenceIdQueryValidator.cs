using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.GetByOccurrence;

/// <summary>
/// Refuses a <see cref="GetAttendanceSheetByTrainingOccurrenceIdQuery"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Whether the caller has such a sheet is the handler's to say, and answers not found (ADR 0122).
/// </remarks>
public sealed class GetAttendanceSheetByTrainingOccurrenceIdQueryValidator : AbstractValidator<GetAttendanceSheetByTrainingOccurrenceIdQuery>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public GetAttendanceSheetByTrainingOccurrenceIdQueryValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
