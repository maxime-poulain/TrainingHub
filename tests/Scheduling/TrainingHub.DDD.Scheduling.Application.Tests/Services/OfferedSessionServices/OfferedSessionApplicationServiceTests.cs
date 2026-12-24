using AwesomeAssertions;
using TrainingHub.DDD.Scheduling.Application.Tests.Helpers;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.Enrollments;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDD.Scheduling.Application.Tests.Services.OfferedSessionServices;

/// <summary>
/// What anybody reads of a training's sessions before enrolling, run against a database (ADR 0128).
/// </summary>
public sealed class OfferedSessionApplicationServiceTests : IAsyncLifetime
{
    private TrainingSessionServiceTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionServiceTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A published session is offered with when, how, where, its price and the seats left.
    /// </summary>
    [Fact]
    public async Task APublishedSession_IsOffered_WithTheSeatsLeft()
    {
        var published = await _fixture.APublishedSessionAsync();

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(published.TrainingId, new PageRequest()));

        var offered = page.Items.Should().ContainSingle().Which;
        offered.Id.Should().Be(published.Id);
        offered.Mode.Should().Be("Hybrid");
        offered.VenueName.Should().Be("Residence Palace");
        offered.City.Should().Be("Brussels");
        offered.Price.AmountIncludingVat.Should().Be(544.5m);
        offered.Occurrences.Should().ContainSingle();
        offered.OnsiteSeatsLeft.Should().Be(12);
    }

    /// <summary>A seat taken in the room is a seat less on offer there.</summary>
    [Fact]
    public async Task ASeatTaken_IsASeatLessOnOffer()
    {
        var session = await _fixture.APublishedSessionAsync();
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = session.Id, Seat = "Onsite" }))).ShouldBeSuccess();

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(session.TrainingId, new PageRequest()));

        page.Items.Single().OnsiteSeatsLeft.Should().Be(11);
    }

    /// <summary>A remote participant takes no seat from the room: only the room is counted.</summary>
    [Fact]
    public async Task ARemoteParticipant_LeavesTheRoomsSeatsAsTheyWere()
    {
        var session = await _fixture.APublishedSessionAsync();
        (await _fixture.RunAsMemberAsync(service => service.EnrollAsync(
            new EnrollmentRequest { TrainingSessionId = session.Id, Seat = "Remote" }))).ShouldBeSuccess();

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(session.TrainingId, new PageRequest()));

        page.Items.Single().OnsiteSeatsLeft.Should().Be(12);
    }

    /// <summary>
    /// ENR-55, ENR-56. A day postponed without a new date stays on offer under its former slot,
    /// marked as awaiting a new date, beside the day that keeps its own, and its trainer reads
    /// since when it waits (ADR 0186).
    /// </summary>
    [Fact]
    public async Task ADayAwaitingANewDate_IsOfferedAsAFormerSlot_AndTellsItsTrainerSinceWhen()
    {
        var session = await _fixture.APublishedSessionOverTwoDaysAsync();
        var days = (await _fixture.ReadBackAsync(session.Id)).Occurrences;
        _fixture.Now = Moments.Now.AddHours(1);
        await _fixture.PostponeWithoutDateAsync(session.Id, days[0].Id);

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(session.TrainingId, new PageRequest()));
        var own = await _fixture.ReadBackAsync(session.Id);

        page.Items.Should().ContainSingle().Which.Occurrences.Select(day => (day.StartsAt, day.Postponed)).Should().Equal(
            (days[0].StartsAt, true), (days[1].StartsAt, false));
        own.Occurrences.Select(day => (day.Postponed, day.PostponedAt)).Should().Equal(
            (true, _fixture.Now), (false, null));
    }

    /// <summary>WAI-12. Before the opening, nobody learns from the offer that a seat is held for a member who waited.</summary>
    [Fact]
    public async Task ASeatHeldBeforeTheOpening_IsNotRevealed()
    {
        var (training, _, next) = await _fixture.WaitingPriorityAsync(served: true);

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(training, new PageRequest()));

        page.Items.Single(session => session.Id == next).OnsiteSeatsLeft.Should().Be(10);
    }

    /// <summary>A draft is offered to nobody, however ready it is.</summary>
    [Fact]
    public async Task ADraft_IsNotOffered()
    {
        var draft = await _fixture.AReadyDraftAsync();

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(draft.TrainingId, new PageRequest()));

        page.Items.Should().BeEmpty();
    }

    /// <summary>Once its enrollment has closed, a session is no longer offered.</summary>
    [Fact]
    public async Task ASessionWhoseEnrollmentClosed_IsNoLongerOffered()
    {
        var session = await _fixture.APublishedSessionAsync();
        _fixture.Now = new DateTimeOffset(2027, 3, 11, 0, 0, 0, TimeSpan.Zero);

        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(session.TrainingId, new PageRequest()));

        page.Items.Should().BeEmpty();
    }

    /// <summary>A training nobody planned a session of is offered in none.</summary>
    [Fact]
    public async Task ATrainingWithNoSession_IsOfferedInNone()
    {
        var page = await _fixture.RunAsVisitorAsync(service => service.GetByTrainingAsync(Guid.NewGuid(), new PageRequest()));

        page.TotalCount.Should().Be(0);
    }
}
