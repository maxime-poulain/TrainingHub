using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Declare;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.GetById;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.RoomClosures.Lift;
using TrainingHub.Shared.Scheduling.Application.Dtos.RoomClosures;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>A message about a closure names it. What may be closed is the domain's to say (ADR 0043, ADR 0046, ADR 0205).</summary>
public sealed class RoomClosureValidatorTests
{
    /// <summary>Only an empty identifier is refused here, even beside a request the domain will refuse.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AMessage_IsValid_WhenItNamesItsClosure(bool named)
    {
        var id = named ? Guid.NewGuid() : Guid.Empty;
        var request = new RoomClosureRequest([], default, default, "");

        new DeclareRoomClosureCommandValidator().Validate(new DeclareRoomClosureCommand(id, request)).IsValid.Should().Be(named);
        new LiftRoomClosureCommandValidator().Validate(new LiftRoomClosureCommand(id)).IsValid.Should().Be(named);
        new GetRoomClosureByIdQueryValidator().Validate(new GetRoomClosureByIdQuery(id)).IsValid.Should().Be(named);
    }
}
