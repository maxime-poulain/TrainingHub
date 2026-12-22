using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Declare;

/// <summary>Refuses a <see cref="DeclareRoomClosureCommand"/> whose identifier is empty.</summary>
public sealed class DeclareRoomClosureCommandValidator : AbstractValidator<DeclareRoomClosureCommand>
{
    /// <summary>Declares the rules.</summary>
    public DeclareRoomClosureCommandValidator()
    {
        RuleFor(command => command.RoomClosureId).NotEmpty();
    }
}
