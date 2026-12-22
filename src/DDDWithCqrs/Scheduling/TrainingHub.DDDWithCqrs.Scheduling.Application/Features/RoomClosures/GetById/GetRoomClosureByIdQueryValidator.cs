using FluentValidation;

namespace TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;

/// <summary>Refuses a <see cref="GetRoomClosureByIdQuery"/> whose identifier is empty.</summary>
public sealed class GetRoomClosureByIdQueryValidator : AbstractValidator<GetRoomClosureByIdQuery>
{
    /// <summary>Declares the rules.</summary>
    public GetRoomClosureByIdQueryValidator()
    {
        RuleFor(query => query.RoomClosureId).NotEmpty();
    }
}
