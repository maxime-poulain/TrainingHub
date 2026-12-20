using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.RemoveUnavailability;

/// <summary>Refuses an empty declaration identifier before entering the domain.</summary>
public sealed class RemoveUnavailabilityCommandValidator : AbstractValidator<RemoveUnavailabilityCommand>
{
    /// <summary>Declares the rules.</summary>
    public RemoveUnavailabilityCommandValidator()
    {
        RuleFor(command => command.UnavailabilityId).NotEmpty();
    }
}
