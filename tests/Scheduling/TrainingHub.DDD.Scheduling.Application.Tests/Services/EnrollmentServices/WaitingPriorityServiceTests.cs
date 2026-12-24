using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.EnrollmentServices;

/// <summary>
/// WAI-12 to WAI-14 and WAI-16 through the Application Service: a member who waited reads, accepts or gives up what their
/// priority brings them (ADR 0213).
/// </summary>
public sealed class WaitingPriorityServiceTests : IAsyncLifetime
{
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <inheritdoc />
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <inheritdoc />
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>The seat held before the opening is found by training, and taken once its terms were read.</summary>
    [Fact]
    public async Task Enroll_WithASeatHeldBeforeTheOpening_TakesItAgainstItsTerms()
    {
        var (training, _, next) = await _fixture.WaitingPriorityAsync(served: true);
        var held = (await PriorityAsync(training))!;
        var offer = (await RequestAsync(next))!;
        held.Should().Be(new WaitingPriorityDto(next, offer.Id, Priorities.Start.AddDays(7), null));
        offer.OpensToEverybodyAt.Should().Be(Priorities.Opening);
        Task<Result<Guid>> AcceptAsync(string? terms)
            => _fixture.RunAsMemberAsync(service => service.EnrollFromOfferAsync(next, offer.Id, offerRevision: terms));

        (await AcceptAsync(null)).ShouldContainError(EnrollmentErrorCodes.OfferChanged);
        (await _fixture.ReadSessionAsync(next))!.Occupancy.Total.Should().Be(0);
        var enrollment = (await AcceptAsync(offer.OfferRevision)).ShouldBeSuccess();

        (await _fixture.ReadEnrollmentAsync(enrollment))!.Status.Should().Be(EnrollmentStatus.Confirmed);
        (await PriorityAsync(training)).Should().BeNull();
    }

    /// <summary>
    /// A request outlives its canceled session. Its member reads until when, and leaves it. Nobody else can.
    /// </summary>
    [Fact]
    public async Task LeaveWaitingList_OfACanceledSession_GivesUpThePriority()
    {
        var (training, earlier, _) = await _fixture.WaitingPriorityAsync(served: false);
        var request = (await RequestAsync(earlier))!;
        request.PriorityUntil.Should().Be(Moments.ScheduleIn(30).StartsAt.AddMonths(12));
        (await PriorityAsync(training)).Should().Be(new WaitingPriorityDto(earlier, request.Id, null, request.PriorityUntil));
        Task<Result> LeaveAsync() => _fixture.RunAsMemberAsync(service => service.LeaveWaitingListAsync(earlier, request.Id));
        var member = _fixture.Member;

        _fixture.SignInAsAnotherMember();
        (await LeaveAsync()).ShouldContainError(ErrorCodes.NotFound);
        (await _fixture.ReadSessionAsync(earlier))!.WaitingEntries.Should().ContainSingle().Which.Member.Should().Be(member);

        _fixture.SignInAs(member);
        (await LeaveAsync()).ShouldBeSuccess();
        (await PriorityAsync(training)).Should().BeNull();
        (await LeaveAsync()).ShouldContainError(ErrorCodes.NotFound);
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
        (await RequestAsync(running)).Should().BeNull();

        (await _fixture.RunAsMemberAsync(service => service.JoinWaitingListAsync(running))).ShouldBeSuccess();

        var asked = (await _fixture.ReadSessionAsync(running))!.WaitingEntries.Should().ContainSingle().Which;
        asked.Id.Should().NotBe(former);
        asked.RequestedAt.Should().Be(_fixture.Now);
        (await RequestAsync(running))!.Id.Should().Be(asked.Id.Value);
    }

    private Task<WaitingPriorityDto?> PriorityAsync(Guid training)
        => _fixture.RunAsMemberAsync(service => service.GetWaitingPriorityAsync(training));

    private async Task<WaitingEntryDto?> RequestAsync(Guid session)
        => (await _fixture.RunAsMemberAsync(service => service.GetWaitingEntryAsync(session))).Entry;
}
