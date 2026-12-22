using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.TrainingSessions.InviteAfterClose;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>ENR-61. The trainer authorizes one exception and the member accepts separately.</summary>
public sealed class InviteAfterCloseCommandHandlerTests
{
    /// <summary>A missing reference selects the queue. An empty identifier never does.</summary>
    [Fact]
    public void Validation_RejectsEmptyIdentifiersAndAllowsTheQueue()
    {
        var validator = new InviteAfterCloseCommandValidator();
        var id = Guid.NewGuid();
        validator.Validate(new InviteAfterCloseCommand()).IsValid.Should().BeFalse();
        validator.Validate(new InviteAfterCloseCommand { TrainingSessionId = id, MemberId = Guid.Empty })
            .IsValid.Should().BeFalse();
        validator.Validate(new InviteAfterCloseCommand { TrainingSessionId = id }).IsValid.Should().BeTrue();
    }

    /// <summary>A different trainer has no authority even when the session still has room.</summary>
    [Fact]
    public async Task OnlyTheOwnerCanInvite_AndTheMemberChoosesWhetherToEnroll()
    {
        await using var fixture = await TrainingSessionCommandTestFixture.CreateAsync();
        var id = await fixture.APublishedHybridSessionOverTwoDaysAsync();
        for (var index = 0; index < 4; index++)
        {
            (await fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = id, Seat = "Onsite" }))
                .ShouldBeSuccess();
            fixture.SignInAsAnotherMember();
        }

        fixture.Now = (await fixture.ReadSessionAsync(id))!.EnrollmentPeriod!.ClosesAt;
        var request = new InviteAfterCloseCommand { TrainingSessionId = id, MemberId = fixture.Member.Value, Remote = true };
        (await fixture.SendAsync(request)).ShouldBeSuccess();
        (await fixture.SendAsync(request)).ShouldContainError(TrainingSessionErrorCodes.AlreadyInvited);
        var invited = (await fixture.ReadSessionAsync(id))!;
        invited.Occupancy.Total.Should().Be(4);
        var offer = invited.LateApprovals.Should().ContainSingle().Which;
        offer.ApprovedBy.Should().Be(fixture.Caller);
        fixture.SignInAsAnotherTrainer();
        (await fixture.SendAsync(request)).ShouldContainError(ErrorCodes.NotFound);
        var accept = new EnrollInTrainingSessionCommand
        {
            TrainingSessionId = id,
            Seat = "Onsite",
            WaitingEntryId = offer.OfferId.Value,
            ReviewedOffer = LateOfferRevision.For(invited, offer).Reference
        };
        (await fixture.SendAsync(accept)).ShouldBeSuccess();
        var enrollmentId = accept.EnrollmentId;
        (await fixture.ReadEnrollmentAsync(enrollmentId))!.Seat.Should().Be(DeliveryChoice.Remote);
        (await fixture.ReadSessionAsync(id))!.LateApprovals.Single().AcceptedAt.Should().Be(fixture.Now);
    }
}
