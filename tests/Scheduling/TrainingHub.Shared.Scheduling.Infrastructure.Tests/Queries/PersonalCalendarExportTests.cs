using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>What a member's calendar file says of each class, read through each stack (CAL-13 to CAL-16).</summary>
public class PersonalCalendarExportTests
{
    /// <summary>Read through the shared query or a host's use case.</summary>
    protected virtual Task<PersonalCalendarExportDto> ExportAsync(PersonalCalendarQuery query, ICurrentUserService caller)
        => query.GetExportAsync(caller, CancellationToken.None);

    /// <summary>The file holds what the screen shows and nothing of anybody else's.</summary>
    [Fact]
    public async Task HeldCommitments_AreTheOnesTheCalendarShows()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (attended, first) = Sessions.PublishedOverTwoDays();
        var (taught, second) = Sessions.Published();
        var (foreign, third) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(attended, member);
        var remote = attended.Occurrences.First();
        EnrollmentDomainService.ChangeSeat(attended, enrollment, remote.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        await SaveAsync(store, [first, second, third], [attended, taught, foreign],
            [enrollment, PublishedSessions.Enroll(foreign, UserId.Generate())]);

        await using var read = store.OpenSession();
        var caller = Caller(member, taught.TrainerId);
        var query = Query(read, attended);
        var export = await ExportAsync(query, caller);

        export.TakenAt.Should().Be(Moments.Now);
        var shown = await query.GetAsync(caller, new PageRequest(), CancellationToken.None);
        export.Commitments.Should().HaveCount(3).And.OnlyContain(item => item.Standing == ExportedCommitmentDto.Held);
        export.Commitments.Select(item => (item.TrainingOccurrenceId, item.Role, item.Seat, item.City, item.StartsAt, item.EndsAt))
            .Should().BeEquivalentTo(shown.Items.Select(item =>
                (item.TrainingOccurrenceId, item.Role, item.Seat, item.City, item.StartsAt!.Value, item.EndsAt!.Value)));
        export.Commitments.Single(item => item.TrainingOccurrenceId == remote.Id.Value).City.Should().BeNull();
        export.Commitments.Where(item => item.Role == "Participant").Should().OnlyContain(item => item.TrainingTitle == "Illustration");
        read.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>A class keeps its identity from its first date to its next, by way of having none.</summary>
    [Fact]
    public async Task APostponedClass_AwaitsItsDate_ThenIsHeldAgainUnderTheSameIdentity()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (session, calendar) = Sessions.Published();
        await SaveAsync(store, [calendar], [session], [PublishedSessions.Enroll(session, member)]);
        var id = session.OnlyOccurrenceId();
        var former = session.Occurrences.Single().Schedule;
        await PublishedSessions.PostponeWithoutDateAsync(store, session.Id.Value, id.Value, Moments.Now);

        await using var read = store.OpenSession();
        var query = Query(read);
        var caller = Caller(member, session.TrainerId);
        var pending = (await ExportAsync(query, caller)).Commitments;

        pending.Select(item => item.Role).Should().Equal("Participant", "Trainer");
        pending.Should().OnlyContain(item => item.Standing == ExportedCommitmentDto.AwaitingNewDate
            && item.TrainingOccurrenceId == id.Value && item.StartsAt == former.StartsAt);

        await using (var write = store.OpenSession())
        {
            var stored = (await new TrainingSessionRepository(write).GetByIdAsync(session.Id))!;
            var own = (await new TrainerCalendarRepository(write).GetByTrainerIdAsync(session.TrainerId))!;
            TrainingSessionPlanningDomainService.RescheduleOccurrence(stored, own, id, Moments.ScheduleIn(40),
                RescheduleReason.Unforeseen, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
            await new SchedulingUnitOfWork(write).SaveChangesAsync();
        }

        (await ExportAsync(query, caller)).Commitments.Should().HaveCount(2).And.OnlyContain(item =>
            item.Standing == ExportedCommitmentDto.Held && item.TrainingOccurrenceId == id.Value
            && item.StartsAt == Moments.ScheduleIn(40).StartsAt);
    }

    /// <summary>
    /// A canceled class leaves the session, so the file has to look for it. Whoever enrolled once it
    /// was gone never had it.
    /// </summary>
    [Fact]
    public async Task ACanceledClass_IsCanceledForEveryoneItWasPromisedTo()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var (before, after) = (UserId.Generate(), UserId.Generate());
        var early = PublishedSessions.Enroll(session, before);
        var canceled = session.Occurrences.MaxBy(day => day.Schedule.StartsAt)!;
        var at = Moments.Now.AddHours(1);
        TrainingSessionPlanningDomainService.CancelOccurrence(session, calendar, canceled.Id, Cancellations.ByTheTrainer(at), [])
            .ShouldBeSuccess();
        var late = (await EnrollmentDomainService.EnrollAsync(session, EnrollmentId.Generate(), after, null, DeliveryChoice.Onsite,
            new ParticipantVerifications(), new EnrollmentQuestions(), at.AddHours(1))).ShouldBeSuccess();
        await SaveAsync(store, [calendar], [session], [early, late]);

        await using var read = store.OpenSession();
        var query = Query(read);

        (await ExportAsync(query, Caller(before))).Commitments.Select(item => (item.TrainingOccurrenceId, item.Standing)).Should().Equal(
            (session.OnlyOccurrenceId().Value, ExportedCommitmentDto.Held), (canceled.Id.Value, ExportedCommitmentDto.Canceled));
        (await ExportAsync(query, Caller(after))).Commitments.Should().ContainSingle()
            .Which.TrainingOccurrenceId.Should().Be(session.OnlyOccurrenceId().Value);
        (await ExportAsync(query, Caller(UserId.Generate(), session.TrainerId))).Commitments
            .Single(item => item.TrainingOccurrenceId == canceled.Id.Value).Should().Match<ExportedCommitmentDto>(item =>
                item.Role == "Trainer" && item.Standing == ExportedCommitmentDto.Canceled && item.City == null && item.Mode == null);
    }

    /// <summary>A canceled session keeps the class given before, and cancels the one after for both roles.</summary>
    [Fact]
    public async Task ACanceledSession_KeepsOnlyWhatWasGiven()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        await PublishedSessions.PartlyDeliveredEnrollmentAsync(store, member, canceled: true);
        await using var read = store.OpenSession();
        var trainer = read.TrainingSessions.Single().TrainerId;
        read.ChangeTracker.Clear();

        var commitments = (await ExportAsync(Query(read), Caller(member, trainer))).Commitments;

        commitments.Select(item => (item.Role, item.Standing)).Should().Equal(
            ("Participant", ExportedCommitmentDto.Held), ("Trainer", ExportedCommitmentDto.Held),
            ("Participant", ExportedCommitmentDto.Canceled), ("Trainer", ExportedCommitmentDto.Canceled));
    }

    /// <summary>A declined class is given up, and the rest of the enrollment goes on.</summary>
    [Fact]
    public async Task ADeclinedClass_IsGivenUp_AndTheOtherIsHeld()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, member);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        TrainingSessionPlanningDomainService.RescheduleOccurrence(session, calendar, days[1].Id, Moments.ScheduleIn(40),
            RescheduleReason.Planned, UserId.Generate(), Moments.Now.AddMinutes(1)).ShouldBeSuccess();
        EnrollmentDomainService.DeclineOccurrence(session, enrollment, days[1].Id, days[1].Schedule.StartsAt, Moments.Now.AddHours(1))
            .ShouldBeSuccess();
        await SaveAsync(store, [calendar], [session], [enrollment]);

        await using var read = store.OpenSession();
        (await ExportAsync(Query(read), Caller(member))).Commitments.Select(item => (item.TrainingOccurrenceId, item.Standing))
            .Should().Equal((days[0].Id.Value, ExportedCommitmentDto.Held), (days[1].Id.Value, ExportedCommitmentDto.GivenUp));
    }

    /// <summary>
    /// A class missed on break is said to be so, and an early return holds it again (ENR-70, CAL-19).
    /// One that loses its date meanwhile awaits the next one, break or not.
    /// </summary>
    [Fact]
    public async Task AClassOnBreak_IsMarkedSo_UntilTheEarlyReturn()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (session, calendar) = Sessions.PublishedWeekly();
        var enrollment = PublishedSessions.Enroll(session, member);
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        EnrollmentDomainService.RequestBreak(session, enrollment, [Shown(days[1]), Shown(days[2])], Shown(days[3]), Moments.Now).ShouldBeSuccess();
        await using var write = store.OpenSession();
        write.TrainerCalendars.Add(calendar);
        write.TrainingSessions.Add(session);
        write.Enrollments.Add(enrollment);
        await write.SaveChangesAsync();
        await using var read = store.OpenSession();
        var query = Query(read);

        (await StandingsAsync()).Should().OnlyContain(standing => standing == ExportedCommitmentDto.Held, "nobody approved the break yet");

        EnrollmentDomainService.DecideBreak(session, enrollment, session.TrainerId, Moments.Now, true, Moments.Now).ShouldBeSuccess();
        await write.SaveChangesAsync();
        (await StandingsAsync()).Take(4).Should().Equal(ExportedCommitmentDto.Held,
            ExportedCommitmentDto.OnBreak, ExportedCommitmentDto.OnBreak, ExportedCommitmentDto.Held);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[2].Id, Moments.Now).ShouldBeSuccess();
        await write.SaveChangesAsync();
        (await StandingsAsync()).Take(4).Should().Equal(ExportedCommitmentDto.Held,
            ExportedCommitmentDto.OnBreak, ExportedCommitmentDto.AwaitingNewDate, ExportedCommitmentDto.Held);

        EnrollmentDomainService.ReturnFromBreak(session, enrollment, Moments.Now.AddHours(1)).ShouldBeSuccess();
        await write.SaveChangesAsync();
        (await StandingsAsync()).Take(4).Should().Equal(ExportedCommitmentDto.Held,
            ExportedCommitmentDto.Held, ExportedCommitmentDto.AwaitingNewDate, ExportedCommitmentDto.Held);

        static BreakOccurrence Shown(TrainingOccurrence day) => BreakOccurrence.Create(day.Id, day.Schedule.StartsAt).ShouldBeSuccess();

        async Task<IEnumerable<string>> StandingsAsync()
        {
            var commitments = (await ExportAsync(query, Caller(member))).Commitments;
            commitments.Select(item => item.TrainingOccurrenceId).Should().Equal(days.Select(day => day.Id.Value));
            return commitments.Select(item => item.Standing);
        }
    }

    /// <summary>A withdrawal gives every class up. Enrolling again holds them under the identity they had.</summary>
    [Fact]
    public async Task AWithdrawal_GivesTheClassUp_UntilTheMemberEnrollsAgain()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (session, calendar) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(session, member);
        EnrollmentDomainService.Withdraw(session, enrollment, Moments.Now).ShouldBeSuccess();
        await using var write = store.OpenSession();
        write.TrainerCalendars.Add(calendar);
        write.TrainingSessions.Add(session);
        write.Enrollments.Add(enrollment);
        await write.SaveChangesAsync();

        await using var read = store.OpenSession();
        var query = Query(read);
        var givenUp = (await ExportAsync(query, Caller(member))).Commitments.Should().ContainSingle().Which;
        givenUp.Standing.Should().Be(ExportedCommitmentDto.GivenUp);
        givenUp.Should().Match<ExportedCommitmentDto>(item => item.Seat == null && item.Mode == null && item.City == null);

        write.Enrollments.Add(PublishedSessions.Enroll(session, member));
        await write.SaveChangesAsync();

        var held = (await ExportAsync(query, Caller(member))).Commitments.Should().ContainSingle().Which;
        held.Standing.Should().Be(ExportedCommitmentDto.Held);
        held.TrainingOccurrenceId.Should().Be(givenUp.TrainingOccurrenceId);
    }

    /// <summary>Teaching moves to the colleague who accepts, and back to the organizer once it loses its date.</summary>
    [Fact]
    public async Task AReplacedTrainer_GivesTheClassUp_AndSoDoesTheColleagueOncePostponed()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.Published();
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var account = UserId.Generate();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, colleague, UserId.Generate(), [session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        await using var write = store.OpenSession();
        write.TrainerCalendars.AddRange(initial, colleague);
        write.TrainingSessions.Add(session);
        await write.SaveChangesAsync();
        await using var read = store.OpenSession();
        var query = Query(read);

        (await ExportAsync(query, Caller(account, colleague.Id))).Commitments.Should().BeEmpty("an invitation is no commitment");

        TrainingSessionPlanningDomainService.AnswerReplacement(session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial }, Moments.Now, account).ShouldBeSuccess();
        await write.SaveChangesAsync();

        (await StandingOfAsync(initial.Id)).Should().Be(ExportedCommitmentDto.GivenUp);
        (await StandingOfAsync(colleague.Id)).Should().Be(ExportedCommitmentDto.Held);

        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, colleague, session.OnlyOccurrenceId(), Moments.Now)
            .ShouldBeSuccess();
        await write.SaveChangesAsync();

        (await StandingOfAsync(initial.Id)).Should().Be(ExportedCommitmentDto.AwaitingNewDate);
        (await StandingOfAsync(colleague.Id)).Should().Be(ExportedCommitmentDto.GivenUp);

        async Task<string> StandingOfAsync(TrainerId trainer) =>
            (await ExportAsync(query, Caller(account, trainer))).Commitments.Should().ContainSingle().Which.Standing;
    }

    /// <summary>CAL-12, CAL-16. A class given back is held by its trainer again, and given up by the colleague.</summary>
    [Fact]
    public async Task AClassGivenBack_IsHeldByItsTrainerAgain()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, trainer) = Sessions.Published();
        var colleague = TrainerCalendar.OpenFor(TrainerId.Generate());
        var account = UserId.Generate();
        var day = session.OnlyOccurrenceId();
        TrainingSessionPlanningDomainService.ProposeReplacement(session, colleague, account, [day], Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.AnswerReplacement(session, colleague, session.Replacements.Single().Id, true, true,
            new Dictionary<TrainerId, TrainerCalendar> { [trainer.Id] = trainer }, Moments.Now, account).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.RequestReturn(session, trainer, account, day, Moments.Now).ShouldBeSuccess();
        await using var write = store.OpenSession();
        write.TrainerCalendars.AddRange(trainer, colleague);
        write.TrainingSessions.Add(session);
        await write.SaveChangesAsync();
        await using var read = store.OpenSession();
        var query = Query(read);

        (await StandingsAsync()).Should().Equal([ExportedCommitmentDto.GivenUp, ExportedCommitmentDto.Held], "asking moves nothing");

        TrainingSessionPlanningDomainService.AnswerReturn(session, colleague, trainer, session.Replacements.Last().Id, true, true, Moments.Now)
            .ShouldBeSuccess();
        await write.SaveChangesAsync();

        (await StandingsAsync()).Should().Equal(ExportedCommitmentDto.Held, ExportedCommitmentDto.GivenUp);

        async Task<string[]> StandingsAsync() =>
        [
            (await ExportAsync(query, Caller(account, trainer.Id))).Commitments.Single().Standing,
            (await ExportAsync(query, Caller(account, colleague.Id))).Commitments.Single().Standing
        ];
    }

    /// <summary>
    /// A class booked in another session is the member's until they lose it, and the next file then corrects the last
    /// one. A class merely proposed was never theirs (CAL-13, CAL-16, ENR-80).
    /// </summary>
    [Theory]
    [InlineData("Proposed", null)]
    [InlineData("ProposedThenCanceled", null)]
    [InlineData("Booked", ExportedCommitmentDto.Held)]
    [InlineData("Moved", ExportedCommitmentDto.GivenUp)]
    [InlineData("GivenUp", ExportedCommitmentDto.GivenUp)]
    [InlineData("Canceled", ExportedCommitmentDto.Canceled)]
    public async Task AMakeUpClass_IsHeldOnceBooked_AndCorrectedOnceLost(string step, string? standing)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.TakeMakeUpToAsync(store, scene, member, step);

        await using var read = store.OpenSession();
        var commitments = (await ExportAsync(Query(read, now: scene.Asked), Caller(member))).Commitments;

        commitments.Should().HaveCount(standing is null ? 2 : 3, "their own two classes are there whatever becomes of the other");
        commitments.Where(item => item.TrainingOccurrenceId == scene.HostClass).Select(item => (item.Role, item.Standing))
            .Should().Equal(standing is null ? [] : [("Participant", standing)]);
    }

    /// <summary>The file keeps a make-up class once given, exactly as the screen does (CAL-13).</summary>
    [Theory]
    [InlineData("HostCompleted")]
    [InlineData("HostCanceled")]
    [InlineData("Left")]
    [InlineData("OwnSessionCanceled")]
    public async Task AMakeUpClassGiven_StaysHeld_AsTheCalendarShows(string change)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        await PublishedSessions.ChangeAfterMakeUpAsync(store, scene, change);

        await using var read = store.OpenSession();
        var query = Query(read, now: scene.HostSchedule.EndsAt);
        var commitments = (await ExportAsync(query, Caller(member))).Commitments;

        commitments.Should().ContainSingle(item => item.TrainingOccurrenceId == scene.HostClass)
            .Which.Standing.Should().Be(ExportedCommitmentDto.Held);
        var shown = await query.GetAsync(Caller(member), new PageRequest(), CancellationToken.None);
        commitments.Where(item => item.Standing == ExportedCommitmentDto.Held).Select(item => item.TrainingOccurrenceId)
            .Should().Equal(shown.Items.Select(item => item.TrainingOccurrenceId));
    }

    /// <summary>
    /// ENR-106. A make-up class missed as well is held once, as the screen shows it, and never exported as canceled,
    /// whether or not the member has booked another since.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMissedMakeUpClass_StaysHeldOnce_AsTheCalendarShows(bool bookLater)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        var later = await PublishedSessions.MissMakeUpAsync(store, scene, member, bookLater: bookLater);

        await using var read = store.OpenSession();
        var query = Query(read, now: scene.HostSchedule.EndsAt);
        var commitments = (await ExportAsync(query, Caller(member))).Commitments;

        commitments.Should().OnlyContain(item => item.Role == "Participant" && item.Standing == ExportedCommitmentDto.Held);
        var classes = commitments.Select(item => item.TrainingOccurrenceId).ToList();
        classes.Should().HaveCount(bookLater ? 4 : 3).And.OnlyHaveUniqueItems()
            .And.Contain([scene.Missed, scene.HostClass]);
        classes.Contains(later).Should().Be(bookLater);
        var shown = await query.GetAsync(Caller(member), new PageRequest(), CancellationToken.None);
        classes.Should().Equal(shown.Items.Select(item => item.TrainingOccurrenceId));
    }

    /// <summary>A copy made before the departure is corrected for a make-up class whose new date was still ahead (CAL-16).</summary>
    [Fact]
    public async Task AMakeUpClassMovedPastADeparture_IsGivenUp()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        await PublishedSessions.LeaveBeforeAnInterruptedMakeUpResumesAsync(store, scene);

        await using var read = store.OpenSession();
        (await ExportAsync(Query(read, now: scene.HostSchedule.EndsAt), Caller(member))).Commitments
            .Single(item => item.TrainingOccurrenceId == scene.HostClass).Standing.Should().Be(ExportedCommitmentDto.GivenUp);
    }

    /// <summary>A member who never enrolled has nothing to export, and neither has one whose record has expired.</summary>
    [Fact]
    public async Task NothingIsExported_WithoutAVisibleEnrollment()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        await PublishedSessions.CanceledEnrollmentAsync(store, member);
        await using var read = store.OpenSession();

        (await ExportAsync(Query(read), Caller(UserId.Generate()))).Commitments.Should().BeEmpty();
        (await ExportAsync(Query(read), Caller(member))).Commitments.Should().ContainSingle();
        (await ExportAsync(Query(read, now: Moments.Now.AddDays(800)), Caller(member))).Commitments.Should().BeEmpty();
    }

    private static PersonalCalendarQuery Query(SchedulingDbContext read, TrainingSession? titled = null, DateTimeOffset? now = null)
    {
        Dictionary<Guid, string> known = titled is null ? [] : new() { [titled.TrainingId.Value] = "Illustration" };
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(known);
        return new PersonalCalendarQuery(read, titles.Object, new ManualClock(now ?? Moments.Now));
    }

    private static ICurrentUserService Caller(UserId member, TrainerId? trainer = null)
    {
        var user = new Mock<ICurrentUserService>(MockBehavior.Strict);
        user.SetupGet(item => item.UserId).Returns(member.Value);
        user.SetupGet(item => item.IsTrainer).Returns(trainer is not null);
        if (trainer is not null)
        {
            user.SetupGet(item => item.TrainerId).Returns(trainer.Value);
        }

        return user.Object;
    }

    private static async Task SaveAsync(SchedulingStore store, TrainerCalendar[] calendars, TrainingSession[] sessions, Enrollment[] enrollments)
    {
        await using var seed = store.OpenSession();
        seed.TrainerCalendars.AddRange(calendars);
        seed.TrainingSessions.AddRange(sessions);
        seed.Enrollments.AddRange(enrollments);
        await seed.SaveChangesAsync();
    }
}
