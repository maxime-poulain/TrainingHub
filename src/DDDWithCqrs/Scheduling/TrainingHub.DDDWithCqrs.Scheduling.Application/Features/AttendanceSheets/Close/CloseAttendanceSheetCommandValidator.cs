using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.Close;

/// <summary>
/// Refuses a <see cref="CloseAttendanceSheetCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Whether the occurrence has ended is the sheet's to say, with its own codes (ADR 0016, ADR 0046).
/// </remarks>
public sealed class CloseAttendanceSheetCommandValidator : AbstractValidator<CloseAttendanceSheetCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public CloseAttendanceSheetCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
