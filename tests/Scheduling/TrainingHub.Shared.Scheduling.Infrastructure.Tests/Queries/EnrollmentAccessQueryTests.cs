using AwesomeAssertions;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Queries;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;
using TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;
using Xunit;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Queries;

/// <summary>
/// How an enrollment's holder gets in, read through the real model for the confirmation they are
/// mailed: the part of their seat, and nothing once they no longer take part (ADR 0138).
/// </summary>
public sealed class EnrollmentAccessQueryTests : IAsyncLifetime
{
    private SchedulingStore _store = null!;

    /// <summary>Builds the database this test runs against.</summary>
    public async Task InitializeAsync() => _store = await SchedulingStore.CreateAsync();

    /// <summary>Closes the connection, and the database with it.</summary>
    public async Task DisposeAsync() => await _store.DisposeAsync();

    /// <summary>
    /// A remote seat in a hybrid session reads the remote room; a seat on site reads the place; a
    /// withdrawn enrollment and an unknown one read nothing.
    /// </summary>
    [Fact]
    public async Task EachEnrollment_ReadsTheAccessOfItsOwnSeat()
    {
        var (session, calendar) = Sessions.Published(Deliveries.Hybrid());
        var remote = Enroll(session, DeliveryChoice.Remote);
        var onsite = Enroll(session, DeliveryChoice.Onsite);
        var withdrawn = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.Withdraw(session, withdrawn, Moments.Now).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            var enrollments = new EnrollmentRepository(context);
            enrollments.Add(remote);
            enrollments.Add(onsite);
            enrollments.Add(withdrawn);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        var query = new EnrollmentAccessQuery(reading, new FixedClock(Moments.Now));

        var atEnd = new EnrollmentAccessQuery(reading, new FixedClock(session.Occurrences.Max(day => day.Schedule.EndsAt)));
        (await atEnd.GetByEnrollmentIdAsync(remote.Id.Value)).Should().BeNull();

        var remoteAccess = await query.GetByEnrollmentIdAsync(remote.Id.Value);
        remoteAccess!.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        remoteAccess.Street.Should().BeNull();
        (await query.GetByEnrollmentIdAsync(onsite.Id.Value))!.Street.Should().Be("Rue de la Loi 16");
        (await query.GetByEnrollmentIdAsync(withdrawn.Id.Value)).Should().BeNull();
        (await query.GetByEnrollmentIdAsync(Guid.NewGuid())).Should().BeNull();
    }

    /// <summary>
    /// A participant who follows one day remotely and the other in the room reads both ways in;
    /// one who moved every day to the remote room reads it alone (ADR 0142).
    /// </summary>
    [Fact]
    public async Task AnEnrollmentWhoseSeatChanged_ReadsTheAccessOfTheSeatsItHoldsOverTheDays()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.Select(occurrence => occurrence.Id).ToArray();
        var mixed = Enroll(session, DeliveryChoice.Onsite);
        var moved = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, mixed, days[0], DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        foreach (var day in days)
        {
            EnrollmentDomainService.ChangeSeat(session, moved, day, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        }

        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            var enrollments = new EnrollmentRepository(context);
            enrollments.Add(mixed);
            enrollments.Add(moved);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        var query = new EnrollmentAccessQuery(reading, new FixedClock(Moments.Now));

        var bothWaysIn = await query.GetByEnrollmentIdAsync(mixed.Id.Value);
        bothWaysIn!.Street.Should().Be("Rue de la Loi 16");
        bothWaysIn.RemoteUrl.Should().Be("https://meet.example.com/room-1");
        var remoteAlone = await query.GetByEnrollmentIdAsync(moved.Id.Value);
        remoteAlone!.Street.Should().BeNull();
        remoteAlone.RemoteUrl.Should().Be("https://meet.example.com/room-1");
    }

    /// <summary>
    /// ENR-63. A class held elsewhere is read apart, with its own place, by whoever has a seat in its
    /// room, and the usual place is no longer given for it.
    /// </summary>
    [Fact]
    public async Task AMovedClass_IsReadWithItsOwnPlaceFromASeatInItsRoom()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        var onsite = Enroll(session, DeliveryChoice.Onsite);
        var remote = Enroll(session, DeliveryChoice.Remote);
        TrainingSessionPlanningDomainService.ChangeVenue(session, calendar, days[0].Id, Deliveries.Elsewhere(),
            Deliveries.BurstPipe(), UserId.Generate(), Moments.Now).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(onsite);
            new EnrollmentRepository(context).Add(remote);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        var query = new EnrollmentAccessQuery(reading, new FixedClock(Moments.Now));

        var moved = (await query.GetMovedClassesAsync(onsite.Id.Value)).Should().ContainSingle().Which;
        moved.TrainingOccurrenceId.Should().Be(days[0].Id.Value);
        moved.Notice.Schedule.StartsAt.Should().Be(days[0].Schedule.StartsAt);
        moved.Notice.Access.Street.Should().Be("Rue Haute 3");
        (await query.GetByEnrollmentIdAsync(onsite.Id.Value))!.Street.Should().Be("Rue de la Loi 16");
        (await query.GetMovedClassesAsync(remote.Id.Value)).Should().BeEmpty();
        (await query.GetMovedClassesAsync(Guid.CreateVersion7())).Should().BeEmpty();
        var over = new EnrollmentAccessQuery(reading, new FixedClock(days[1].Schedule.EndsAt));
        (await over.GetMovedClassesAsync(onsite.Id.Value)).Should().BeEmpty();
    }

    /// <summary>
    /// The former slot of a day postponed without a new date gives no way in and keeps nobody active.
    /// The seat held for it is left out, the confirmation stops at the last day that kept its date,
    /// and with every day postponed nothing is read, even inside a former slot (ENR-52, #310).
    /// </summary>
    [Fact]
    public async Task ADayPostponedWithoutANewDate_GivesNoWayIn_AndKeepsNobodyActive()
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(occurrence => occurrence.Schedule.StartsAt).ToArray();
        var mixed = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, mixed, days[1].Id, DeliveryChoice.Remote, Moments.Now).ShouldBeSuccess();
        TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, days[1].Id, Moments.Now).ShouldBeSuccess();
        await using (var context = _store.OpenSession())
        {
            new TrainerCalendarRepository(context).Add(calendar);
            new TrainingSessionRepository(context).Add(session);
            new EnrollmentRepository(context).Add(mixed);
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using (var reading = _store.OpenSession())
        {
            var theDayThatKeptItsDate = await new EnrollmentAccessQuery(reading, new FixedClock(Moments.Now))
                .GetByEnrollmentIdAsync(mixed.Id.Value);
            theDayThatKeptItsDate!.Street.Should().Be("Rue de la Loi 16");
            theDayThatKeptItsDate.RemoteUrl.Should().BeNull();
            (await new EnrollmentAccessQuery(reading, new FixedClock(days[0].Schedule.EndsAt.AddTicks(-1)))
                .GetByEnrollmentIdAsync(mixed.Id.Value)).Should().NotBeNull();
            (await new EnrollmentAccessQuery(reading, new FixedClock(days[0].Schedule.EndsAt))
                .GetByEnrollmentIdAsync(mixed.Id.Value)).Should().BeNull("the former slot of the second day is no end to wait for");
        }

        await using (var context = _store.OpenSession())
        {
            var stored = (await new TrainingSessionRepository(context).GetByIdAsync(session.Id))!;
            var storedCalendar = (await new TrainerCalendarRepository(context).GetByTrainerIdAsync(stored.TrainerId))!;
            TrainingSessionPlanningDomainService.PostponeWithoutDate(stored, storedCalendar, days[0].Id, Moments.Now).ShouldBeSuccess();
            await new SchedulingUnitOfWork(context).SaveChangesAsync();
        }

        await using var afterwards = _store.OpenSession();
        (await new EnrollmentAccessQuery(afterwards, new FixedClock(Moments.Now)).GetByEnrollmentIdAsync(mixed.Id.Value))
            .Should().BeNull();
        (await new EnrollmentAccessQuery(afterwards, new FixedClock(days[0].Schedule.StartsAt.AddHours(1)))
            .GetByEnrollmentIdAsync(mixed.Id.Value)).Should().BeNull();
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

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
