using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.TrainingSessionServices;

/// <summary>ENR-61. The trainer authorizes one exception and the member accepts separately.</summary>
public sealed class LateInvitationTests
{
    /// <summary>A different trainer has no authority even when the session still has room.</summary>
    [Fact]
    public async Task OnlyTheOwnerCanInvite_AndTheMemberChoosesWhetherToEnroll()
    {
        await using var fixture = await TrainingSessionServiceTestFixture.CreateAsync();
        var id = (await fixture.APublishedSessionAsync()).Id;
        for (var index = 0; index < 4; index++)
        {
            (await fixture.RunAsMemberAsync(service => service.EnrollAsync(
                new EnrollmentRequest { TrainingSessionId = id, Seat = "Onsite" }))).ShouldBeSuccess();
            fixture.SignInAsAnotherMember();
        }

        fixture.Now = (await fixture.ReadSessionAsync(id))!.EnrollmentPeriod!.ClosesAt;
        var request = new LateInvitationRequest(fixture.Member.Value, true);
        (await fixture.RunAsync(service => service.InviteAfterCloseAsync(id, request))).ShouldBeSuccess();
        (await fixture.RunAsync(service => service.InviteAfterCloseAsync(id, request)))
            .ShouldContainError(TrainingSessionErrorCodes.AlreadyInvited);
        var invited = (await fixture.ReadSessionAsync(id))!;
        invited.Occupancy.Total.Should().Be(4);
        var offer = invited.LateApprovals.Should().ContainSingle().Which;
        offer.ApprovedBy.Should().Be(fixture.Caller);
        fixture.SignInAsAnotherTrainer();
        (await fixture.RunAsync(service => service.InviteAfterCloseAsync(id, request))).ShouldContainError(ErrorCodes.NotFound);
        var enrollmentId = (await fixture.RunAsMemberAsync(service =>
            service.EnrollFromOfferAsync(id, offer.OfferId.Value, offerRevision: LateOfferRevision.For(invited, offer).Reference))).ShouldBeSuccess();
        (await fixture.ReadEnrollmentAsync(enrollmentId))!.Seat.Should().Be(DeliveryChoice.Remote);
        (await fixture.ReadSessionAsync(id))!.LateApprovals.Single().AcceptedAt.Should().Be(fixture.Now);
    }
}
