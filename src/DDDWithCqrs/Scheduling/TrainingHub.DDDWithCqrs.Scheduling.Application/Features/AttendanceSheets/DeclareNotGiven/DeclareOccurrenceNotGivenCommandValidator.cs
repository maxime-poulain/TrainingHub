using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.AttendanceSheets.DeclareNotGiven;

/// <summary>
/// Refuses a <see cref="DeclareOccurrenceNotGivenCommand"/> whose identifiers are empty.
/// </summary>
/// <remarks>
/// Nothing about the cause or the note: the contract declares the cause present, and which causes exist and how long a note may be are the domain's to say (ADR 0043).
/// </remarks>
public sealed class DeclareOccurrenceNotGivenCommandValidator : AbstractValidator<DeclareOccurrenceNotGivenCommand>
{
    /// <summary>
    /// Declares the rules.
    /// </summary>
    public DeclareOccurrenceNotGivenCommandValidator()
    {
        RuleFor(command => command.TrainingSessionId).NotEmpty();
        RuleFor(command => command.TrainingOccurrenceId).NotEmpty();
    }
}
