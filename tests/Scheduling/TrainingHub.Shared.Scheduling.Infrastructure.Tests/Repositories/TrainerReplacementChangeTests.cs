using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Errors;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Common.Results;
using TrainingHub.Shared.Scheduling.Application.Changes;
using TrainingHub.Shared.Scheduling.Application.Dtos.Replacements;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Repositories;

/// <summary>Each request runs with its own tracked session, just as at the two HTTP boundaries.</summary>
public class TrainerReplacementChangeTests
{
    private readonly Mock<ICurrentUserService> _user = new();
    private readonly Mock<IActiveTrainerAccountQuery> _trainers = new();
    private readonly Mock<IAccountVerificationQuery> _accounts = new();
    private readonly Mock<ITrainingTitleQuery> _titles = new();
    private readonly Mock<TimeProvider> _clock = new();

    /// <summary>A proposal holds no room. A later reservation stops acceptance without changing the invitation.</summary>
    [Fact]
    public async Task ABookedRoomPreventsMovingTheClassOnAcceptance()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var place = TrainingLocation.Create(Deliveries.Location().Address,
            roomCode: RoomCode.Create("A").ShouldBeSuccess()).ShouldBeSuccess();
        var delivery = DeliveryConfiguration.Create(DeliveryMode.Onsite, place, Deliveries.Seats(12)).ShouldBeSuccess();
        var (session, initial) = Sessions.Published(delivery);
        var candidate = TrainerId.Generate();
        var account = UserId.Generate();
        var date = new DateOnly(2027, 4, 1);
        var request = new ReplacementProposalRequest(session.Id.Value, candidate.Value,
            [session.OnlyOccurrenceId().Value], date, new TimeOnly(10, 0), new TimeOnly(13, 0), true);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAsync(candidate.Value, It.IsAny<CancellationToken>())).ReturnsAsync(account.Value);
        _accounts.Setup(query => query.IsVerifiedAsync(account.Value, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _user.SetupGet(user => user.UserId).Returns(UserId.Generate().Value);
        _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
            (await ProposeAsync(seed, request, false)).ShouldBeSuccess();
        }

        await using (var booking = store.OpenSession())
        {
            var (other, calendar) = Sessions.ReadyDraft(delivery);
            TrainingSessionPlanningDomainService.ChangeOccurrenceSchedule(other, calendar,
                other.OnlyOccurrenceId(), Moments.ScheduleIn(31), Moments.Now).ShouldBeSuccess();
            other.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();
            booking.TrainingSessions.Add(other);
            booking.TrainerCalendars.Add(calendar);
            await booking.SaveChangesAsync();
        }

        _user.SetupGet(user => user.TrainerId).Returns(candidate.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        await using (var accept = store.OpenSession())
        {
            (await AcceptAsync(accept, session.Id.Value, session.Replacements.Single().Id.Value))
                .ShouldContainError(TrainingSessionErrorCodes.RoomUnavailable);
        }

        await using var verify = store.OpenSession();
        var stored = await new TrainingSessionRepository(verify).GetPublishedAsync(session.Id);
        stored!.Occurrences.Single().Schedule.Should().Be(Moments.ScheduleIn(30));
        stored.Replacements.Single().Outcome.Should().Be(TrainerReplacement.Pending);
        (await new TrainerCalendarRepository(verify).GetByTrainerIdAsync(candidate)).Should().BeNull();
    }

    /// <summary>Taking a seat after an invitation stops acceptance of the entire selection.</summary>
    [Fact]
    public async Task AConflictingEnrollment_PreventsTemporaryTeaching()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var candidate = TrainerId.Generate();
        var account = UserId.Generate();
        var request = new ReplacementProposalRequest(session.Id.Value, candidate.Value,
            [.. session.Occurrences.Select(day => day.Id.Value)], null, null, null, true);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAsync(candidate.Value, It.IsAny<CancellationToken>())).ReturnsAsync(account.Value);
        _accounts.Setup(query => query.IsVerifiedAsync(account.Value, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _user.SetupGet(user => user.UserId).Returns(UserId.Generate().Value);
        _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
            (await ProposeAsync(seed, request, false)).ShouldBeSuccess();
        }

        await using (var enroll = store.OpenSession())
        {
            var (other, calendar) = Sessions.Published();
            enroll.TrainingSessions.Add(other);
            enroll.TrainerCalendars.Add(calendar);
            enroll.Enrollments.Add(PublishedSessions.Enroll(other, account));
            await enroll.SaveChangesAsync();
        }

        _user.SetupGet(user => user.TrainerId).Returns(candidate.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        await using (var accept = store.OpenSession())
        {
            (await AcceptAsync(accept, session.Id.Value, session.Replacements.Single().Id.Value))
                .ShouldContainError(TrainingSessionErrorCodes.CommitmentConflict);
        }

        await using var verify = store.OpenSession();
        var stored = await new TrainingSessionRepository(verify).GetPublishedAsync(session.Id);
        stored!.Occurrences.Should().OnlyContain(day => day.ReplacementTrainerId == null);
        stored.Replacements.Single().Outcome.Should().Be(TrainerReplacement.Pending);
        (await new TrainerCalendarRepository(verify).GetByTrainerIdAsync(candidate)).Should().BeNull();
    }

    /// <summary>An unrelated trainer sees no duties. The colleague can answer the invitation but cannot manage the session.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OnlyTheInvitedColleague_CanAnswerAnAuthorizedRequest(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var candidate = TrainerId.Generate();
        var account = UserId.Generate();
        var slot = session.Occurrences.Last();
        var request = new ReplacementProposalRequest(session.Id.Value, candidate.Value, [slot.Id.Value], null, null, null, true);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _trainers.Setup(query => query.FindAsync(candidate.Value, It.IsAny<CancellationToken>())).ReturnsAsync(account.Value);
        _accounts.Setup(query => query.IsVerifiedAsync(account.Value, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [session.TrainingId.Value] = "Example" });
        _user.SetupGet(user => user.UserId).Returns(UserId.Generate().Value);
        _user.SetupGet(user => user.TrainerId).Returns(TrainerId.Generate().Value);
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
        }

        await using (var unrelated = store.OpenSession())
        {
            (await ReadAsync(unrelated, false)).Items.Should().BeEmpty();
            (await ProposeAsync(unrelated, request, false)).ShouldContainError(ErrorCodes.NotFound);
        }

        if (!administration)
        {
            _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        }

        await using (var submit = store.OpenSession())
        {
            (await ProposeAsync(submit, request with { QualificationConfirmed = false }, administration))
                .ShouldBeFailure();
            (await ProposeAsync(submit, request, administration)).ShouldBeSuccess();
        }

        await using (var read = store.OpenSession())
        {
            var pending = (await ReadAsync(read, administration)).Items.Single();
            pending.Slots.Single(item => item.OccurrenceId == slot.Id.Value).InvitationId.Should().BeNull();
            var invitation = (await new TrainingSessionRepository(read).GetByIdAsync(session.Id))!.Replacements.Single();
            (await AcceptAsync(read, session.Id.Value, invitation.Id.Value))
                .ShouldContainError(ErrorCodes.NotFound);
        }

        _user.SetupGet(user => user.TrainerId).Returns(candidate.Value);
        _user.SetupGet(user => user.UserId).Returns(account.Value);
        await using (var accept = store.OpenSession())
        {
            var invitation = (await ReadAsync(accept, false)).Items.Single().Slots.Single();
            invitation.OccurrenceId.Should().Be(slot.Id.Value);
            (await AcceptAsync(accept, session.Id.Value, invitation.InvitationId!.Value))
                .ShouldBeSuccess();
        }

        await using var verify = store.OpenSession();
        var sessions = new TrainingSessionRepository(verify);
        (await OwnTrainingSessionChange.FindOwnAsync(sessions, candidate, session.Id.Value)).Should().BeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, candidate, session.Id.Value, slot.Id.Value, CancellationToken.None))
            .Should().NotBeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, initial.Id, session.Id.Value, slot.Id.Value, CancellationToken.None))
            .Should().BeNull();
        (await OwnTrainingSessionChange.FindTeachingAsync(sessions, candidate, session.Id.Value,
            session.Occurrences.First().Id.Value, CancellationToken.None)).Should().BeNull();
        var replacementView = (await ReadAsync(verify, false)).Items.Single();
        replacementView.Slots.Single().CanPropose.Should().BeFalse();
        replacementView.CanReviewParticipants.Should().BeFalse();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(slot.Schedule.StartsAt);
        (await ReadAsync(verify, false)).Items.Single().CanReviewParticipants.Should().BeTrue();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(slot.Schedule.EndsAt);
        (await ReadAsync(verify, false)).Items.Single().CanReviewParticipants.Should().BeFalse();
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        var ownerView = (await ReadAsync(verify, false)).Items.Single();
        ownerView.Slots.Single(item => item.OccurrenceId == slot.Id.Value).CanPropose.Should().BeTrue();
    }

    /// <summary>A certain postponement affects one appointment without needing a candidate or another date.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task PostponeWithoutDate_RestrictsTheOrganizerAndChecksTheOriginalTime(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var slot = session.Occurrences.First();
        var request = new PostponeOccurrenceRequest(session.Id.Value, slot.Id.Value, slot.Schedule.StartsAt);
        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now);
        _user.SetupGet(user => user.TrainerId).Returns(TrainerId.Generate().Value);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [session.TrainingId.Value] = "Example" });
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.Add(session);
            seed.TrainerCalendars.Add(initial);
            await seed.SaveChangesAsync();
        }

        await using (var unrelated = store.OpenSession())
        {
            (await PostponeAsync(unrelated, request, false)).ShouldContainError(ErrorCodes.NotFound);
        }

        if (!administration)
        {
            _user.SetupGet(user => user.TrainerId).Returns(initial.Id.Value);
        }

        await using (var submit = store.OpenSession())
        {
            var stale = request with { ExpectedStart = request.ExpectedStart.AddMinutes(1) };
            (await PostponeAsync(submit, stale, administration)).ShouldContainError(ErrorCodes.ConcurrencyConflict);
            (await PostponeAsync(submit, request, administration)).ShouldBeSuccess();
        }

        await using var verify = store.OpenSession();
        var slots = (await ReadAsync(verify, administration)).Items.Single().Slots;
        var postponed = slots.Single(item => item.OccurrenceId == slot.Id.Value);
        postponed.Postponed.Should().BeTrue();
        postponed.CanPostpone.Should().BeFalse();
        postponed.CandidateId.Should().BeNull();
        slots.Single(item => item.OccurrenceId != slot.Id.Value).CanPostpone.Should().BeTrue();
        var stored = await new TrainingSessionRepository(verify).GetByIdAsync(session.Id);
        stored!.Replacements.Should().BeEmpty();
        stored.Occurrences.Single(item => item.Id == slot.Id).PostponedAt.Should().Be(Moments.Now);
    }

    /// <summary>
    /// ENR-56. The trainer and the administration read since when each occurrence awaits a new
    /// date, the session that has waited longest first: nothing else brings an old postponement
    /// back in front of whoever must set its date (ADR 0186).
    /// </summary>
    /// <param name="administration">Whether the administration reads, rather than the trainer.</param>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADayAwaitingANewDate_SaysSinceWhen_AndTheLongestWaitComesFirst(bool administration)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        // The roles are dealt against the order of the identifiers, the last tie-break of the page,
        // so that the wait alone explains the order read.
        var sessions = new[] { 30, 31, 32 }.Select(days => PublishedSessions.Planned(calendar, days))
            .OrderByDescending(session => session.Id.Value.ToString(), StringComparer.Ordinal).ToArray();
        var (longest, recent, dated) = (sessions[0], sessions[1], sessions[2]);
        _user.SetupGet(user => user.TrainerId).Returns(calendar.Id.Value);
        _titles.Setup(query => query.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        await using (var seed = store.OpenSession())
        {
            seed.TrainingSessions.AddRange(dated, recent, longest);
            seed.TrainerCalendars.Add(calendar);
            await seed.SaveChangesAsync();
        }

        foreach (var (session, hours) in new[] { (longest, 1), (recent, 2) })
        {
            var slot = session.Occurrences.Single();
            _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now.AddHours(hours));
            await using var postpone = store.OpenSession();
            (await PostponeAsync(
                postpone, new PostponeOccurrenceRequest(session.Id.Value, slot.Id.Value, slot.Schedule.StartsAt), administration))
                .ShouldBeSuccess();
        }

        _clock.Setup(clock => clock.GetUtcNow()).Returns(Moments.Now.AddHours(3));
        await using var read = store.OpenSession();
        var listed = (await ReadAsync(read, administration)).Items;

        listed.Select(item => item.TrainingSessionId).Should().Equal(longest.Id.Value, recent.Id.Value, dated.Id.Value);
        listed.Select(item => item.Slots.Single().PostponedAt).Should().Equal(
            Moments.Now.AddHours(1), Moments.Now.AddHours(2), null);
        listed.Select(item => item.Slots.Single().Postponed).Should().Equal(true, true, false);
    }

    /// <summary>Declare the appointment impossible through the shared change or a host's use case.</summary>
    protected virtual Task<Result> PostponeAsync(SchedulingDbContext context, PostponeOccurrenceRequest request, bool administration)
        => Change(context).PostponeAsync(request, administration, CancellationToken.None);

    /// <summary>Propose through the shared change or a host's use case.</summary>
    protected virtual Task<Result> ProposeAsync(SchedulingDbContext context, ReplacementProposalRequest request, bool administration)
        => Change(context).ProposeAsync(request, administration, CancellationToken.None);

    /// <summary>Accept through the shared change or a host's use case.</summary>
    protected virtual Task<Result> AcceptAsync(SchedulingDbContext context, Guid sessionId, Guid invitationId)
        => Change(context).AnswerAsync(sessionId, invitationId, true, CancellationToken.None);

    /// <summary>Read through the shared query or a host's use case.</summary>
    protected virtual Task<PagedResult<ReplacementSessionDto>> ReadAsync(SchedulingDbContext context, bool administration)
        => Read(context).GetAsync(administration, new PageRequest(), CancellationToken.None);

    /// <summary>The request-scoped change and its repositories.</summary>
    protected TrainerReplacementChange Change(SchedulingDbContext context) => new(
        new TrainingSessionRepository(context), new TrainerCalendarRepository(context), new EnrollmentRepository(context),
        _trainers.Object, _accounts.Object, _user.Object, new SchedulingUnitOfWork(context), _clock.Object);

    /// <summary>The trainer's view at the test clock.</summary>
    protected ReplacementScheduleQuery Read(SchedulingDbContext context) =>
        new(context, _user.Object, _titles.Object, _clock.Object);
}
