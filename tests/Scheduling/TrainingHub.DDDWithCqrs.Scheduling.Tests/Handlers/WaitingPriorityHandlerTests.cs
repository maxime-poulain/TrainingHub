using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.JoinWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.LeaveWaitingList;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// WAI-12 to WAI-14 and WAI-16 through the command and query handlers: a member who waited reads, accepts or gives up what
/// their priority brings them (ADR 0213).
/// </summary>
public sealed class WaitingPriorityHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <inheritdoc />
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <inheritdoc />
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>The seat held before the opening is found by training, and taken once its terms were read.</summary>
    [Fact]
    public async Task Enroll_WithASeatHeldBeforeTheOpening_TakesItAgainstItsTerms()
    {
        var (training, _, next) = await _fixture.WaitingPriorityAsync(served: true);
        var held = (await _fixture.GetWaitingPriorityAsync(training))!;
        var offer = (await _fixture.GetWaitingEntryAsync(next)).Entry!;
        held.Should().Be(new WaitingPriorityDto(next, offer.Id, Priorities.Start.AddDays(7), null));
        offer.OpensToEverybodyAt.Should().Be(Priorities.Opening);
        EnrollInTrainingSessionCommand Accept(string? terms) => new()
        {
            TrainingSessionId = next,
            Seat = "Onsite",
            WaitingEntryId = offer.Id,
            ReviewedOffer = terms
        };

        (await _fixture.SendAsync(Accept(null))).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        (await _fixture.ReadSessionAsync(next))!.Occupancy.Total.Should().Be(0);
        var accept = Accept(offer.OfferRevision);
        (await _fixture.SendAsync(accept)).ShouldBeSuccess();

        (await _fixture.GetEnrollmentAsync(accept.EnrollmentId))!.Status.Should().Be("Confirmed");
        (await _fixture.GetWaitingPriorityAsync(training)).Should().BeNull();
    }

    /// <summary>
    /// A request outlives its canceled session. Its member reads until when, and leaves it. Nobody else can.
    /// </summary>
    [Fact]
    public async Task LeaveWaitingList_OfACanceledSession_GivesUpThePriority()
    {
        var (training, earlier, _) = await _fixture.WaitingPriorityAsync(served: false);
        var request = (await _fixture.GetWaitingEntryAsync(earlier)).Entry!;
        request.PriorityUntil.Should().Be(Moments.ScheduleIn(30).StartsAt.AddMonths(12));
        (await _fixture.GetWaitingPriorityAsync(training)).Should().Be(new WaitingPriorityDto(earlier, request.Id, null, request.PriorityUntil));
        var leave = new LeaveWaitingListCommand { TrainingSessionId = earlier, WaitingEntryId = request.Id };
        var member = _fixture.Member;

        _fixture.SignInAsAnotherMember();
        (await _fixture.SendAsync(leave)).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(earlier))!.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(member);

        _fixture.SignInAs(member);
        (await _fixture.SendAsync(leave)).ShouldBeSuccess();
        (await _fixture.GetWaitingPriorityAsync(training)).Should().BeNull();
        (await _fixture.SendAsync(leave)).ShouldContainError(ErrorCodes.NotFound);
    }

    /// <summary>
    /// WAI-16. A member who let a seat go elsewhere has no request left here, and asking again makes a new one, even
    /// before the worker saw their silence.
    /// </summary>
    [Fact]
    public async Task JoinWaitingList_AfterASeatLeftUnanswered_MakesANewRequest()
    {
        var running = await _fixture.WaitedForBesideASilenceAsync();
        var former = (await _fixture.ReadSessionAsync(running))!.WaitingEntries.Single().Id;
        (await _fixture.GetWaitingEntryAsync(running)).Entry.Should().BeNull();

        (await _fixture.SendAsync(new JoinWaitingListCommand { TrainingSessionId = running })).ShouldBeSuccess();

        var asked = (await _fixture.ReadSessionAsync(running))!.WaitingEntries.Should().ContainSingle().Which;
        asked.Id.Should().NotBe(former);
        asked.RequestedAt.Should().Be(_fixture.Now);
        (await _fixture.GetWaitingEntryAsync(running)).Entry!.Id.Should().Be(asked.Id.Value);
    }
}
