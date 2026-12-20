using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.ChangeUnavailability;

/// <summary>Refuses an empty declaration identifier before entering the domain.</summary>
public sealed class ChangeUnavailabilityCommandValidator : AbstractValidator<ChangeUnavailabilityCommand>
{
    /// <summary>Declares the rules.</summary>
    public ChangeUnavailabilityCommandValidator()
    {
        RuleFor(command => command.UnavailabilityId).NotEmpty();
    }
}
