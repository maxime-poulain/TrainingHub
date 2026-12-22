using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerReplacements.ChangeVenue;

/// <summary>Require the class, the start the organizer confirmed, a place and a reason.</summary>
public sealed class ChangeOccurrenceVenueCommandValidator : AbstractValidator<ChangeOccurrenceVenueCommand>
{
    /// <summary>Reject an unidentified class. What makes an address is the domain's to say.</summary>
    public ChangeOccurrenceVenueCommandValidator()
    {
        RuleFor(command => command.Move.TrainingSessionId).NotEmpty();
        RuleFor(command => command.Move.OccurrenceId).NotEmpty();
        RuleFor(command => command.Move.ExpectedStart).NotEmpty();
        RuleFor(command => command.Move.Place).NotNull();
        RuleFor(command => command.Move.Reason).NotEmpty();
    }
}
