using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.CorrectTaughtMinutes;

/// <summary>Check the route identifiers. The sheet validates the declaration.</summary>
public sealed class CorrectTaughtMinutesCommandValidator : AbstractValidator<CorrectTaughtMinutesCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public CorrectTaughtMinutesCommandValidator()
    {
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
