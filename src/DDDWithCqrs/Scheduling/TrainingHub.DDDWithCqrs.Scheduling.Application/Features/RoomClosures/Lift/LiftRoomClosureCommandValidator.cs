using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Lift;

/// <summary>Refuses a <see cref="LiftRoomClosureCommand"/> whose identifier is empty.</summary>
public sealed class LiftRoomClosureCommandValidator : AbstractValidator<LiftRoomClosureCommand>
{
    /// <summary>Declares the rules.</summary>
    public LiftRoomClosureCommandValidator()
    {
        RuleFor(command => command.RoomClosureId).NotEmpty();
    }
}
