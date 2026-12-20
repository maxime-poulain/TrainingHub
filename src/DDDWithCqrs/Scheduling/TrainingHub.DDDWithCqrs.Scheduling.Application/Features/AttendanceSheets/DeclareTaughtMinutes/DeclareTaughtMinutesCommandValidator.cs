using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareTaughtMinutes;

/// <summary>Check the route identifiers. The sheet validates the declaration.</summary>
public sealed class DeclareTaughtMinutesCommandValidator : AbstractValidator<DeclareTaughtMinutesCommand>
{
    /// <summary>Reject empty identifiers.</summary>
    public DeclareTaughtMinutesCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
