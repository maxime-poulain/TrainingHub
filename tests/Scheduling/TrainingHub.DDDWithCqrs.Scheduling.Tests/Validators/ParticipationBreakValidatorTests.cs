using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RequestParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.RetractParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.ReturnFromParticipationBreak;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.DecideParticipationBreak;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Validators;

/// <summary>
/// A message about a break names every identifier it needs. Which classes make a break is the
/// domain's to say (ADR 0043, ADR 0046, ADR 0199).
/// </summary>
public sealed class ParticipationBreakValidatorTests
{
    private static readonly DateTimeOffset Start = new(2027, 3, 15, 8, 0, 0, TimeSpan.Zero);

    /// <summary>A request that names its enrollment, a class and a return is valid, even when no break is made of them.</summary>
    [Fact]
    public void Request_NamingItsClasses_IsValid()
    {
        var shown = new BreakOccurrenceRequest(Guid.NewGuid(), Start);

        Valid(new ParticipationBreakRequest([shown], shown)).Should().BeTrue();
    }

    /// <summary>A request without a class, without a return or with an unnamed class is refused.</summary>
    [Fact]
    public void Request_LeavingAClassOut_IsRefused()
    {
        var shown = new BreakOccurrenceRequest(Guid.NewGuid(), Start);
        var unnamed = new BreakOccurrenceRequest(Guid.Empty, Start);

        Valid(null!).Should().BeFalse();
        Valid(new ParticipationBreakRequest([], shown)).Should().BeFalse();
        Valid(new ParticipationBreakRequest([shown], null!)).Should().BeFalse();
        Valid(new ParticipationBreakRequest([shown, null!], shown)).Should().BeFalse();
        Valid(new ParticipationBreakRequest([unnamed], shown)).Should().BeFalse();
        Valid(new ParticipationBreakRequest([shown], unnamed)).Should().BeFalse();
    }

    /// <summary>No message goes on without the enrollment it is about.</summary>
    [Fact]
    public void AnyMessage_WithoutItsIdentifiers_IsRefused()
    {
        var shown = new BreakOccurrenceRequest(Guid.NewGuid(), Start);
        new RequestParticipationBreakCommandValidator()
            .Validate(new RequestParticipationBreakCommand(Guid.Empty, new ParticipationBreakRequest([shown], shown)))
            .Errors.Should().ContainSingle();
        new RetractParticipationBreakCommandValidator().Validate(new RetractParticipationBreakCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new RetractParticipationBreakCommandValidator().Validate(new RetractParticipationBreakCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
        new ReturnFromParticipationBreakCommandValidator().Validate(new ReturnFromParticipationBreakCommand(Guid.Empty)).IsValid.Should().BeFalse();
        new ReturnFromParticipationBreakCommandValidator().Validate(new ReturnFromParticipationBreakCommand(Guid.NewGuid())).IsValid.Should().BeTrue();
        new DecideParticipationBreakCommandValidator()
            .Validate(new DecideParticipationBreakCommand(Guid.Empty, Guid.Empty, Start, true)).Errors.Should().HaveCount(2);
        new DecideParticipationBreakCommandValidator()
            .Validate(new DecideParticipationBreakCommand(Guid.NewGuid(), Guid.NewGuid(), Start, false)).IsValid.Should().BeTrue();
    }

    private static bool Valid(ParticipationBreakRequest requested)
        => new RequestParticipationBreakCommandValidator().Validate(new RequestParticipationBreakCommand(Guid.NewGuid(), requested)).IsValid;
}
