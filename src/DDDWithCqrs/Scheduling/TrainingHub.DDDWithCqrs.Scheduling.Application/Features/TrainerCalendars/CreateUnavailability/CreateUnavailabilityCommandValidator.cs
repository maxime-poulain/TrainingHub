using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainerCalendars.CreateUnavailability;

/// <summary>Refuses an empty declaration identifier before entering the domain.</summary>
public sealed class CreateUnavailabilityCommandValidator : AbstractValidator<CreateUnavailabilityCommand>
{
    /// <summary>Declares the rules.</summary>
    public CreateUnavailabilityCommandValidator()
    {
        RuleFor(command => command.UnavailabilityId).NotEmpty();
    }
}
