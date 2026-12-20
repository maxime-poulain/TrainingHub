using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Open;

/// <summary>
/// Refuses a <see cref="OpenAttendanceSheetCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Whether the occurrence has started is the sheet's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class OpenAttendanceSheetCommandValidator : AbstractValidator<OpenAttendanceSheetCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public OpenAttendanceSheetCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
