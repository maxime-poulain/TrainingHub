using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Infrastructure.Offer;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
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

    /// <summary>A scheduled seat can grant access. A postponed seat cannot, even on a delayed retry.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Postponement_RemovesOnlyTheAffectedAccess(bool postponeBoth)
    {
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var days = session.Occurrences.OrderBy(day => day.Schedule.StartsAt).ToArray();
        var enrollment = Enroll(session, DeliveryChoice.Onsite);
        EnrollmentDomainService.ChangeSeat(session, enrollment, days[0].Id, DeliveryChoice.Remote, Moments.Now)
            .ShouldBeSuccess();
        foreach (var day in days.Take(postponeBoth ? 2 : 1))
        {
            TrainingSessionPlanningDomainService.PostponeWithoutDate(session, calendar, day.Id, Moments.Now)
                .ShouldBeSuccess();
        }

        await using (var context = _store.OpenSession())
        {
            context.TrainerCalendars.Add(calendar);
            context.TrainingSessions.Add(session);
            context.Enrollments.Add(enrollment);
            await context.SaveChangesAsync();
        }

        await using var reading = _store.OpenSession();
        (await reading.TrainingSessions.OfferedFor(session.TrainingId, Moments.Now).AnyAsync()).Should().BeFalse();
        (await reading.VisibleEnrollments(Moments.Now.AddYears(3)).AnyAsync()).Should().BeTrue();
        var access = await new EnrollmentAccessQuery(reading, new FixedClock(Moments.Now))
            .GetByEnrollmentIdAsync(enrollment.Id.Value);
        if (postponeBoth)
        {
            access.Should().BeNull();
        }
        else
        {
            access!.Street.Should().NotBeNull();
            access.RemoteUrl.Should().BeNull();
        }

        var reminder = new OccurrenceReminderQuery(reading);
        (await reminder.GetByEnrollmentIdAsync(enrollment.Id.Value, days[0].Id.Value)).Should().BeNull();
        var later = new EnrollmentAccessQuery(reading, new FixedClock(days[1].Schedule.EndsAt));
        (await later.GetByEnrollmentIdAsync(enrollment.Id.Value)).Should().BeNull();
    }

    private static Enrollment Enroll(Domain.Aggregates.TrainingSessionAggregate.TrainingSession session, DeliveryChoice seat)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                Sessions.Title,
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
