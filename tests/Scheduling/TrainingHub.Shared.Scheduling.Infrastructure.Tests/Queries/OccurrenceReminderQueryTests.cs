using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Application.Queries;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// What a reminder says of an occurrence, read through the real model when it is written: the day
/// and its rank, the way in from the enrollment's own seat, and nothing once there is nothing to
/// attend (ADR 0140).
/// </summary>
public sealed class OccurrenceReminderQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A confirmed seat, reads the occurrence, which day of the session it is, and the way in from
    /// its own seat alone.
    /// </summary>
    [Fact]
    public async Task AConfirmedSeat_ReadsTheDayItsRankAndItsOwnWayIn()
    {
        var (session, calendar) = Sessions.Published(Deliveries.Hybrid());
        var secondDay = AddADay(session, calendar);
        var remote = Enroll(session, DeliveryChoice.Remote);
        var onsite = Enroll(session, DeliveryChoice.Onsite);
        await StoreAsync(calendar, session, remote, onsite);

        var forTheRemoteSeat = await AskAsync(remote.Id, secondDay);
        var forTheSeatInTheRoom = await AskAsync(onsite.Id, session.Occurrences.First().Id);

        forTheRemoteSeat.Should().BeEquivalentTo(new
        {
            StartsAt = Moments.Now.AddDays(31),
            EndsAt = Moments.Now.AddDays(31).AddHours(3),
            OccurrenceNumber = 2,
            OccurrenceCount = 2,
            Seat = "Remote",
        });
        forTheRemoteSeat!.Access!.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        forTheRemoteSeat.Access.Street.Should().BeNull("a remote seat does not read the place (ADR 0138)");
        forTheSeatInTheRoom!.OccurrenceNumber.Should().Be(1);
        forTheSeatInTheRoom.Access!.Street.Should().Be("Rue de la Loi 16");
        forTheSeatInTheRoom.Access.RemoteUrl.Should().BeNull("a seat in the room does not read the remote room (ADR 0138)");
    }

    /// <summary>Even a reminder queued before the absence cannot announce an uncovered occurrence.</summary>
    [Fact]
    public async Task AwaitingCover_AnAlreadyQueuedReminderReadsNothing()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        session.RequestReplacement([session.OnlyOccurrenceId()], Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        (await AskAsync(enrollment.Id, session.OnlyOccurrenceId())).Should().BeNull();
    }

    /// <summary>
    /// A reminder queued before its day was postponed without a new date reads nothing, so a late
    /// delivery or a retry announces no former slot. Once a date is set, the reminder owed for the
    /// new start reads that start (ENR-52, NOT-21, #310).
    /// </summary>
    [Fact]
    public async Task PostponedWithoutANewDate_AnAlreadyQueuedReminderReadsNothing_UntilADateIsSet()
    {
        var (session, calendar) = Sessions.Published();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        var day = session.OnlyOccurrenceId();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        (await AskAsync(enrollment.Id, day)).Should().BeNull("a former slot is no appointment (ADR 0186)");

        await using (var context = _store.OpenSession())
        {
            var sessions = new TrainingSessionRepository(context);
            var calendars = new TrainerCalendarRepository(context);
            var stored = (await sessions.GetByIdAsync(session.Id))!;
            var itsCalendar = (await calendars.GetByTrainerIdAsync(stored.TrainerId))!;
            TrainingSessionPlanningDomainService.RescheduleOccurrence(
                    stored, itsCalendar, day, Moments.ScheduleIn(days: 40), RescheduleReason.Unforeseen,
                    UserId.Create(Guid.NewGuid()), Moments.Now.AddDays(1))
                .ShouldBeSuccess();
            sessions.Update(stored);
            calendars.Update(itsCalendar);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        (await AskAsync(enrollment.Id, day))!.StartsAt.Should().Be(Moments.Now.AddDays(40));
    }

    /// <summary>
    /// A seat changed for one day, reads that day's seat and its way in; the other day reads the
    /// seat enrolled in (ADR 0142).
    /// </summary>
    [Fact]
    public async Task ASeatChangedForADay_ReadsThatDaysSeatAndItsWayIn()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.Select(occurrence => occurrence.Id).ToArray();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, enrollment, days[1], DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        await StoreAsync(calendar, session, enrollment);

        var forTheDayInTheRoom = await AskAsync(enrollment.Id, days[0]);
        var forTheRemoteDay = await AskAsync(enrollment.Id, days[1]);

        forTheDayInTheRoom!.Seat.Should().Be("Onsite");
        forTheDayInTheRoom.Access!.Street.Should().Be("Rue de la Loi 16");
        forTheDayInTheRoom.Access.RemoteUrl.Should().BeNull();
        forTheRemoteDay!.Seat.Should().Be("Remote");
        forTheRemoteDay.Access!.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        forTheRemoteDay.Access.Street.Should().BeNull();
    }

    /// <summary>
    /// A seat given back, a canceled session, an occurrence the session does not hold and an
    /// unknown enrollment, read nothing.
    /// </summary>
    [Fact]
    public async Task NothingLeftToAttend_ReadsNothing()
    {
        var (session, calendar) = Sessions.Published();
        var kept = Enroll(session, DeliveryChoice.Onsite);
        var withdrawn = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        var (canceled, itsCalendar) = Sessions.Published();
        var heldUntilCanceled = Enroll(canceled, DeliveryChoice.Onsite);
        TrainingSessionPlanningDomainService.Cancel(canceled, itsCalendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        await StoreAsync(calendar, session, kept, withdrawn);
        await StoreAsync(itsCalendar, canceled, heldUntilCanceled);

        (await AskAsync(kept.Id, session.OnlyOccurrenceId())).Should().NotBeNull();
        (await AskAsync(withdrawn.Id, session.OnlyOccurrenceId())).Should().BeNull();
        (await AskAsync(heldUntilCanceled.Id, canceled.OnlyOccurrenceId())).Should().BeNull();
        (await AskAsync(kept.Id, TrainingOccurrenceId.Generate())).Should().BeNull();
        (await AskAsync(EnrollmentId.Generate(), session.OnlyOccurrenceId())).Should().BeNull();
    }

    // A second day, planned while nobody holds a seat yet.
    private static TrainingOccurrenceId AddADay(TrainingSession session, TrainerCalendar calendar)
    {
        var id = TrainingOccurrenceId.Generate();

        TrainingSessionPlanningDomainService.PlanOccurrence(session, calendar, id, Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess();

        return id;
    }

    private static Enrollment Enroll(TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                UserId.Create(Guid.NewGuid()),
                null,
                seat,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();

    private async Task StoreAsync(TrainerCalendar calendar, TrainingSession session, params Enrollment[] enrollments)
    {
        await using var context = _store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        var repository = new EnrollmentRepository(context);

        foreach (var enrollment in enrollments)
        {
            repository.Add(enrollment);
        }

        await new SchedulingUnitOfWork(context).SaveChangesAsync();
    }

    private async Task<OccurrenceReminderDto?> AskAsync(EnrollmentId enrollmentId, TrainingOccurrenceId occurrenceId)
    {
        await using var context = _store.OpenSession();

        return await new OccurrenceReminderQuery(context).GetByEnrollmentIdAsync(enrollmentId.Value, occurrenceId.Value);
    }
}
