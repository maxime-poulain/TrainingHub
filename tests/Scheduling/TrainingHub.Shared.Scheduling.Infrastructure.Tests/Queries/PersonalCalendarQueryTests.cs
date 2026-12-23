using AwesomeAssertions;
using Moq;
using TrainingHub.Shared.Application.Queries;
using TrainingHub.Shared.Common.Pagination;
using TrainingHub.Shared.Scheduling.Application.Dtos.PersonalCalendars;
using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.ThirdParty.EfCore;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>Exercise the same relational read through each stack.</summary>
public class PersonalCalendarQueryTests
{
    /// <summary>Read through the shared projection or a host's use case.</summary>
    protected virtual Task<PagedResult<PersonalCalendarEntryDto>> ReadAsync(PersonalCalendarQuery query, ICurrentUserService caller, PageRequest paging)
        => query.GetAsync(caller, paging, CancellationToken.None);

    /// <summary>Keep both roles in a collision, including when a page ends between them.</summary>
    [Fact]
    public async Task BothRoles_ShareOneOrderAndKeepTheirEffectiveSeatsAcrossPages()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (attended, first) = Sessions.PublishedOverTwoDays();
        var (taught, second) = Sessions.Published();
        var enrollment = PublishedSessions.Enroll(attended, member);
        var day = attended.Occurrences.First();
        EnrollmentDomainService.ChangeSeat(attended, enrollment, day.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();

        await using (var seed = store.OpenSession())
        {
            seed.TrainerCalendars.AddRange(first, second);
            seed.TrainingSessions.AddRange(attended, taught);
            seed.Enrollments.Add(enrollment);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(item => item.UserId).Returns(member.Value);
        user.SetupGet(item => item.IsTrainer).Returns(true);
        user.SetupGet(item => item.TrainerId).Returns(taught.TrainerId.Value);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string> { [attended.TrainingId.Value] = "Illustration" });
        var query = new PersonalCalendarQuery(read, titles.Object, new ManualClock(Moments.Now));

        var page = await ReadAsync(query, user.Object, new());
        page.TotalCount.Should().Be(3);
        page.Items.Select(item => item.Overlaps).Should().Equal(true, true, false);
        var attending = page.Items.Single(item => item.TrainingOccurrenceId == day.Id.Value);
        attending.EnrollmentId.Should().Be(enrollment.Id.Value);
        attending.TrainingTitle.Should().Be("Illustration");
        attending.Role.Should().Be("Participant");
        attending.Seat.Should().Be("Remote");
        attending.City.Should().BeNull();
        page.Items[^1].Seat.Should().Be("Onsite");
        page.Items.Single(item => item.Role == "Trainer").EnrollmentId.Should().BeNull();

        var next = await ReadAsync(query, user.Object, new() { Page = 2, PageSize = 1 });
        next.Items.Single().Should().Be(page.Items[1]);
        (await ReadAsync(query, user.Object, new() { Page = int.MaxValue })).Items.Should().BeEmpty();

        await PublishedSessions.PostponeWithoutDateAsync(store, attended.Id.Value, day.Id.Value, Moments.Now);
        var changed = await ReadAsync(query, user.Object, new());
        changed.Items.Should().OnlyContain(item => !item.Overlaps);
        var pending = changed.Items[^1];
        pending.TrainingOccurrenceId.Should().Be(day.Id.Value);
        pending.StartsAt.Should().BeNull();
        pending.EndsAt.Should().BeNull();
        read.ChangeTracker.Entries().Should().BeEmpty();
    }

    /// <summary>
    /// The journeys of a day follow the place of each class, not that of its session, and only the
    /// two classes a short one separates are flagged, whichever page they fall on.
    /// </summary>
    [Theory]
    [InlineData(0, true)]
    [InlineData(59, true)]
    [InlineData(60, false)]
    public async Task AShortTrip_IsFlaggedApartFromOverlaps_FromTheReplacementVenue(int gap, bool shortTrip)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (attended, first) = Sessions.PublishedOverTwoDays();
        var (taught, second) = Sessions.ReadyDraft(schedule: StartingAfter(Moments.ScheduleIn(30), gap));
        taught.PublishOnOffer(second, Moments.Now).ShouldBeSuccess();
        var enrollment = PublishedSessions.Enroll(attended, member);
        var day = attended.Occurrences.MinBy(item => item.Schedule.StartsAt)!;

        await using var write = store.OpenSession();
        write.TrainerCalendars.AddRange(first, second);
        write.TrainingSessions.AddRange(attended, taught);
        write.Enrollments.Add(enrollment);
        await write.SaveChangesAsync();
        await using var read = store.OpenSession();
        var (query, user) = CalendarOf(read, member, taught.TrainerId);

        (await ReadAsync(query, user, new())).Items.Should().OnlyContain(item => !item.ShortTrip, "both classes share an address");

        TrainingSessionPlanningDomainService.ChangeVenue(attended, first, day.Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), Cancellations.Trainer, Moments.Now).ShouldBeSuccess();
        await write.SaveChangesAsync();

        var page = await ReadAsync(query, user, new());
        page.Items.Select(item => item.ShortTrip).Should().Equal(shortTrip, shortTrip, false);
        page.Items.Should().OnlyContain(item => !item.Overlaps);
        (await ReadAsync(query, user, new() { Page = 2, PageSize = 1 })).Items.Single().Should().Be(page.Items[1]);

        EnrollmentDomainService.ChangeSeat(attended, enrollment, day.Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        await write.SaveChangesAsync();
        (await ReadAsync(query, user, new())).Items.Should().OnlyContain(item => !item.ShortTrip, "nobody travels to a remote class");
    }

    private static OccurrenceSchedule StartingAfter(OccurrenceSchedule previous, int minutes)
    {
        var start = previous.EndsAt.AddMinutes(minutes);
        return OccurrenceSchedule.Create(start, start.AddHours(2)).ShouldBeSuccess();
    }

    private static (PersonalCalendarQuery Query, ICurrentUserService User) CalendarOf(
        SchedulingDbContext read, UserId member, TrainerId? trainer = null, DateTimeOffset? now = null)
    {
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(item => item.UserId).Returns(member.Value);
        user.SetupGet(item => item.IsTrainer).Returns(trainer is not null);
        user.SetupGet(item => item.TrainerId).Returns(trainer?.Value ?? Guid.Empty);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        return (new PersonalCalendarQuery(read, titles.Object, new ManualClock(now ?? Moments.Now)), user.Object);
    }

    /// <summary>An invitation changes neither calendar until the candidate accepts.</summary>
    [Fact]
    public async Task Replacement_TransfersOnlyTheAcceptedOccurrence()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var (session, initial) = Sessions.PublishedOverTwoDays();
        var candidate = TrainerCalendar.OpenFor(TrainerId.Generate());
        var first = session.Occurrences.First();
        var account = UserId.Generate();
        TrainingSessionPlanningDomainService.ProposeReplacement(
            session, candidate, UserId.Generate(), [first.Id], Moments.Now).ShouldBeSuccess();

        await using var seed = store.OpenSession();
        seed.TrainerCalendars.AddRange(initial, candidate);
        seed.TrainingSessions.Add(session);
        await seed.SaveChangesAsync();

        await using var read = store.OpenSession();
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(item => item.UserId).Returns(account.Value);
        user.SetupGet(item => item.IsTrainer).Returns(true);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var query = new PersonalCalendarQuery(read, titles.Object, new ManualClock(Moments.Now));
        user.SetupGet(item => item.TrainerId).Returns(initial.Id.Value);
        (await ReadAsync(query, user.Object, new())).TotalCount.Should().Be(2);
        user.SetupGet(item => item.TrainerId).Returns(candidate.Id.Value);
        (await ReadAsync(query, user.Object, new())).Items.Should().BeEmpty();

        var calendars = new Dictionary<TrainerId, TrainerCalendar> { [initial.Id] = initial };
        TrainingSessionPlanningDomainService.AnswerReplacement(
            session, candidate, session.Replacements.Single().Id, true, true, calendars, Moments.Now, account).ShouldBeSuccess();
        await seed.SaveChangesAsync();

        var replacement = (await ReadAsync(query, user.Object, new())).Items.Single();
        replacement.TrainingOccurrenceId.Should().Be(first.Id.Value);
        replacement.IsReplacement.Should().BeTrue();
        user.SetupGet(item => item.TrainerId).Returns(initial.Id.Value);
        (await ReadAsync(query, user.Object, new())).Items.Single().TrainingOccurrenceId.Should().Be(session.Occurrences.Last().Id.Value);
    }

    /// <summary>The participant keeps the current appointment, including departure at its start.</summary>
    [Fact]
    public async Task LeavingAtTheFirstStartRemovesOnlyTheLaterAppointment()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = PublishedSessions.Enroll(session, member);
        var first = session.Occurrences.MinBy(day => day.Schedule.StartsAt)!;
        EnrollmentDomainService.Leave(session, enrollment, first.Schedule.StartsAt).ShouldBeSuccess();
        await using (var seed = store.OpenSession())
        {
            seed.TrainerCalendars.Add(calendar);
            seed.TrainingSessions.Add(session);
            seed.Enrollments.Add(enrollment);
            await seed.SaveChangesAsync();
        }

        await using var read = store.OpenSession();
        var user = new Mock<ICurrentUserService>();
        user.SetupGet(item => item.UserId).Returns(member.Value);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var query = new PersonalCalendarQuery(read, titles.Object, new ManualClock(first.Schedule.StartsAt));

        var page = await ReadAsync(query, user.Object, new());
        page.Items.Should().ContainSingle().Which.TrainingOccurrenceId.Should().Be(first.Id.Value);
    }

    /// <summary>An ordinary member sees past appointments, never canceled future ones or another member's data.</summary>
    [Fact]
    public async Task Cancellation_KeepsOnlyEarlierAppointmentsOfTheCaller()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var enrollmentId = await PublishedSessions.PartlyDeliveredEnrollmentAsync(store, member, canceled: true);
        await PublishedSessions.CanceledEnrollmentAsync(store, member);
        await PublishedSessions.PartlyDeliveredEnrollmentAsync(store, UserId.Generate(), canceled: false);
        await using var read = store.OpenSession();
        var user = new Mock<ICurrentUserService>(MockBehavior.Strict);
        user.SetupGet(item => item.UserId).Returns(member.Value);
        user.SetupGet(item => item.IsTrainer).Returns(false);
        var titles = new Mock<ITrainingTitleQuery>();
        titles.Setup(item => item.FindTitlesAsync(It.IsAny<IReadOnlyCollection<Guid>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<Guid, string>());
        var clock = new ManualClock(Moments.Now.AddDays(40));
        var query = new PersonalCalendarQuery(read, titles.Object, clock);
        (await ReadAsync(query, user.Object, new())).Items.Single().EnrollmentId.Should().Be(enrollmentId);

        clock.Advance(TimeSpan.FromDays(800));
        (await ReadAsync(query, user.Object, new())).Items.Should().BeEmpty();
    }

    /// <summary>
    /// A class given to make up another belongs to the history like any other, whatever happens afterwards to the
    /// session that gave it or to the participant's own enrollment (CAL-12).
    /// </summary>
    [Theory]
    [InlineData("HostCompleted")]
    [InlineData("HostCanceled")]
    [InlineData("Left")]
    [InlineData("OwnSessionCanceled")]
    public async Task AMakeUpClassGiven_StaysInTheHistory(string change)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        await PublishedSessions.ChangeAfterMakeUpAsync(store, scene, change);

        await using var read = store.OpenSession();
        var (query, user) = CalendarOf(read, member, now: scene.HostSchedule.EndsAt);

        var entry = (await ReadAsync(query, user, new())).Items.Where(item => item.TrainingSessionId == scene.Host)
            .Should().ContainSingle("the guest follows one class of that session").Which;
        entry.TrainingOccurrenceId.Should().Be(scene.HostClass);
        entry.EnrollmentId.Should().Be(scene.Enrollment);
        entry.IsMakeUp.Should().BeTrue();
        entry.Seat.Should().Be("Onsite");
    }

    /// <summary>
    /// AC-ENR-87. A make-up class missed as well stays beside the class it was to make up once the member asks again,
    /// marked absent or not marked at all.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMissedMakeUpClass_StaysInTheHistory_OnceAnotherIsAskedFor(bool marked)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        await using var read = store.OpenSession();
        var (query, user) = CalendarOf(read, member, now: scene.HostSchedule.EndsAt);
        var before = (await ReadAsync(query, user, new())).Items;

        await PublishedSessions.MissMakeUpAsync(store, scene, member, marked);

        var after = (await ReadAsync(query, user, new())).Items;
        after.Should().Equal(before, "asking again rewrites nothing of the past");
        after.Should().ContainSingle(item => item.TrainingOccurrenceId == scene.Missed).Which.IsMakeUp.Should().BeFalse();
        after.Should().ContainSingle(item => item.IsMakeUp).Which.Should().Match<PersonalCalendarEntryDto>(item =>
            item.TrainingOccurrenceId == scene.HostClass && item.EnrollmentId == scene.Enrollment && item.Seat == "Onsite");
    }

    /// <summary>ENR-106. The missed make-up class and the one booked after it each show once, until their enrollment expires (RET-01).</summary>
    [Fact]
    public async Task ASecondMakeUpClass_ShowsBesideTheMissedOne_UntilTheirEnrollmentExpires()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        var later = await PublishedSessions.MissMakeUpAsync(store, scene, member, bookLater: true);
        var expiry = scene.MissedSchedule.EndsAt.AddDays(7).AddMonths(24);

        await using var read = store.OpenSession();
        foreach (var now in new[] { scene.HostSchedule.EndsAt, expiry.AddSeconds(-1) })
        {
            var (query, user) = CalendarOf(read, member, now: now);
            var items = (await ReadAsync(query, user, new())).Items;
            items.Should().HaveCount(4).And.ContainSingle(item => item.TrainingOccurrenceId == scene.Missed);
            items.Where(item => item.IsMakeUp).Select(item => item.TrainingOccurrenceId).Should().Equal(scene.HostClass, later);
        }

        var (expired, caller) = CalendarOf(read, member, now: expiry);
        (await ReadAsync(expired, caller, new())).Items.Should().BeEmpty();
    }

    /// <summary>A make-up class the member never booked, or lost before it began, was not missed and is not shown.</summary>
    [Theory]
    [InlineData("Proposed")]
    [InlineData("ProposedThenCanceled")]
    [InlineData("Moved")]
    [InlineData("GivenUp")]
    [InlineData("Canceled")]
    public async Task AMakeUpClassNeverHeldOrLost_IsNotShown(string step)
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.TakeMakeUpToAsync(store, scene, member, step);

        await using var read = store.OpenSession();
        var (query, user) = CalendarOf(read, member, now: scene.Asked);

        (await ReadAsync(query, user, new())).Items.Should().HaveCount(2, "their own two classes are there whatever becomes of the other")
            .And.OnlyContain(item => item.TrainingSessionId == scene.Session && !item.IsMakeUp);
    }

    /// <summary>A departure ends a make-up class whose new date is still ahead, as it ends the others.</summary>
    [Fact]
    public async Task AMakeUpClassMovedPastADeparture_IsNoLongerTheirs()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        await PublishedSessions.LeaveBeforeAnInterruptedMakeUpResumesAsync(store, scene);

        await using var read = store.OpenSession();
        var (query, user) = CalendarOf(read, member, now: scene.HostSchedule.EndsAt);

        (await ReadAsync(query, user, new())).Items.Should().ContainSingle().Which.TrainingOccurrenceId.Should().Be(scene.Missed);
    }

    /// <summary>A make-up class leaves the history with the enrollment it belongs to (RET-01).</summary>
    [Fact]
    public async Task AMakeUpClass_ExpiresWithItsEnrollment()
    {
        await using var store = await SchedulingStore.CreateAsync();
        var member = UserId.Generate();
        var scene = await PublishedSessions.MissedClassAsync(store, member, laterHostClass: true);
        await PublishedSessions.BookMakeUpAsync(store, scene, member);
        var expiry = scene.MissedSchedule.EndsAt.AddDays(7).AddMonths(24);

        await using var read = store.OpenSession();
        var (last, user) = CalendarOf(read, member, now: expiry.AddSeconds(-1));
        (await ReadAsync(last, user, new())).Items.Should().ContainSingle(item => item.IsMakeUp);
        var (expired, _) = CalendarOf(read, member, now: expiry);
        (await ReadAsync(expired, user, new())).Items.Should().BeEmpty();
    }
}
