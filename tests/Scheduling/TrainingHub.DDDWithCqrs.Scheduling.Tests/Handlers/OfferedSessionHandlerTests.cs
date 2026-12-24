using AwesomeAssertions;
using TrainingHub.DDDWithCqrs.Scheduling.Application.Features.Enrollments.Enroll;
using TrainingHub.DDDWithCqrs.Scheduling.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using Xunit;

namespace TrainingHub.DDDWithCqrs.Scheduling.Tests.Handlers;

/// <summary>
/// The offer anybody reads and the enrollments a member reads, through the CQRS stack's query
/// handlers, against a database (ADR 0128).
/// </summary>
public sealed class OfferedSessionHandlerTests : IAsyncLifetime
{
    private TrainingSessionCommandTestFixture _fixture = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _fixture = await TrainingSessionCommandTestFixture.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _fixture.DisposeAsync();

    /// <summary>
    /// A published session is offered with the seats left, and a seat taken is a seat less.
    /// </summary>
    [Fact]
    public async Task APublishedSession_IsOffered_AndASeatTakenIsASeatLess()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        (await _fixture.SendAsync(new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" }))
            .ShouldBeSuccess();

        var page = await _fixture.GetOfferedSessionsAsync(trainingId);

        var offered = page.Items.Should().ContainSingle().Which;
        offered.Id.Should().Be(trainingSessionId);
        offered.Mode.Should().Be("Onsite");
        offered.City.Should().Be("Brussels");
        offered.OnsiteSeatsLeft.Should().Be(11);
        offered.Price.AmountExcludingVat.Should().Be(450m);
    }

    /// <summary>
    /// A trainer reads their sessions of a training, draft or published; another trainer reads none
    /// (ADR 0122).
    /// </summary>
    [Fact]
    public async Task TheTrainersSessionsOfATraining_AreTheirsAlone()
    {
        var publishedId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(publishedId))!.TrainingId.Value;

        var page = await _fixture.GetTrainingSessionsAsync(trainingId);

        page.Items.Should().ContainSingle().Which.Status.Should().Be("Published");
        _fixture.SignInAsAnotherTrainer();
        (await _fixture.GetTrainingSessionsAsync(trainingId)).Items.Should().BeEmpty();
    }

    /// <summary>
    /// ENR-55, ENR-56. A day postponed without a new date stays on offer under its former slot,
    /// marked as awaiting a new date, beside the day that keeps its own, and its trainer reads
    /// since when it waits (ADR 0186).
    /// </summary>
    [Fact]
    public async Task ADayAwaitingANewDate_IsOfferedAsAFormerSlot_AndTellsItsTrainerSinceWhen()
    {
        var trainingSessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var stored = (await _fixture.ReadSessionAsync(trainingSessionId))!;
        var days = stored.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        _fixture.Now = Moments.Now.AddHours(1);
        await _fixture.PostponeWithoutDateAsync(trainingSessionId, days[0].Id.Value);

        var offered = (await _fixture.GetOfferedSessionsAsync(stored.TrainingId.Value)).Items.Should().ContainSingle().Which;
        var own = (await _fixture.GetTrainingSessionsAsync(stored.TrainingId.Value)).Items.Should().ContainSingle().Which;

        offered.Occurrences.Select(day => (day.StartsAt, day.Postponed)).Should().Equal(
            (days[0].Schedule.StartsAt, true), (days[1].Schedule.StartsAt, false));
        own.Occurrences.Select(day => (day.Postponed, day.PostponedAt)).Should().Equal(
            (true, _fixture.Now), (false, null));
    }

    /// <summary>
    /// SES-35. Alone or in the list, its trainer reads the session as held while a colleague teaches its class,
    /// and as free once a colleague declined.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ItsTrainer_ReadsWhetherAReplacementHoldsIt_AloneAndInTheList(bool held)
    {
        var sessionId = await _fixture.APublishedHybridSessionOverTwoDaysAsync();
        var stored = (await _fixture.ReadSessionAsync(sessionId))!;
        var occurrenceId = stored.Occurrences.First().Id.Value;
        (await _fixture.SessionDetailAsync(sessionId))!.HeldByAReplacement.Should().BeFalse("nobody was asked");
        await (held
            ? _fixture.LeaveCoverUnansweredAsync(sessionId, occurrenceId, TrainerId.Generate())
            : _fixture.DeclineCoverAsync(sessionId, occurrenceId));

        (await _fixture.SessionDetailAsync(sessionId))!.HeldByAReplacement.Should().Be(held);
        (await _fixture.GetTrainingSessionsAsync(stored.TrainingId.Value))
            .Items.Should().ContainSingle().Which.HeldByAReplacement.Should().Be(held);
    }

    /// <summary>WAI-12. Before the opening, nobody learns from the offer that a seat is held for a member who waited.</summary>
    [Fact]
    public async Task ASeatHeldBeforeTheOpening_IsNotRevealed()
    {
        var (training, _, next) = await _fixture.WaitingPriorityAsync(served: true);

        (await _fixture.GetOfferedSessionsAsync(training)).Items.Single(session => session.Id == next)
            .OnsiteSeatsLeft.Should().Be(10);
    }

    /// <summary>A draft is offered to nobody, however ready it is.</summary>
    [Fact]
    public async Task ADraft_IsNotOffered()
    {
        var draftId = await _fixture.AReadyDraftAsync();
        var trainingId = (await _fixture.ReadSessionAsync(draftId))!.TrainingId.Value;

        (await _fixture.GetOfferedSessionsAsync(trainingId)).Items.Should().BeEmpty();
    }

    /// <summary>
    /// A member's enrollments read the session they are for, and its training's title as the
    /// Catalog states it.
    /// </summary>
    [Fact]
    public async Task MyEnrollments_ReadTheSessionAndItsTrainingsTitle()
    {
        var trainingSessionId = await _fixture.APublishedSessionAsync();
        var trainingId = (await _fixture.ReadSessionAsync(trainingSessionId))!.TrainingId.Value;
        _fixture.NameTraining(trainingId, "Event storming, hands on");
        var enroll = new EnrollInTrainingSessionCommand { TrainingSessionId = trainingSessionId, Seat = "Onsite" };
        (await _fixture.SendAsync(enroll)).ShouldBeSuccess();

        var listed = (await _fixture.GetMemberEnrollmentsAsync()).Items.Single();
        var read = await _fixture.GetEnrollmentAsync(enroll.EnrollmentId);

        foreach (var enrollment in new[] { listed, read! })
        {
            enrollment.Session.Should().BeEquivalentTo(new
            {
                Id = trainingSessionId,
                TrainingId = trainingId,
                TrainingTitle = "Event storming, hands on",
                Status = "Published",
                Mode = "Onsite",
                City = "Brussels"
            });
        }
    }
}
