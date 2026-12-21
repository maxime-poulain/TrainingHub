using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.AttendanceSheetAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;
using TrainingHub.Shared.Scheduling.Infrastructure.Repositories;

namespace TrainingHub.Shared.Scheduling.Infrastructure.Tests.Helpers;

/// <summary>
/// Published sessions with one on-site occurrence, and the enrollments members take in them, built
/// through the domain the way a use case builds them.
/// </summary>
public static class PublishedSessions
{
    /// <summary>A published session whose only occurrence starts in the given number of days.</summary>
    /// <param name="calendar">The calendar of the trainer who delivers it.</param>
    /// <param name="days">How many days from now its occurrence starts.</param>
    /// <returns>The session, published on offer.</returns>
    public static TrainingSession Planned(TrainerCalendar calendar, int days)
    {
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null);
        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(calendar, Moments.Now).ShouldBeSuccess();

        return session;
    }

    /// <summary>Stores an enrollment canceled with its session before the first start.</summary>
    public static async Task<Guid> CanceledEnrollmentAsync(SchedulingStore store, UserId member)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.Published();
        var enrollment = Enroll(session, member);
        TrainingSessionPlanningDomainService.Cancel(session, calendar, Cancellations.ByTheTrainer(Moments.Now)).ShouldBeSuccess();
        EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();

        await using var context = store.OpenSession();
        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();

        return enrollment.Id.Value;
    }

    /// <summary>One taught occurrence and another lost to cancellation or explicitly not given.</summary>
    public static async Task<Guid> PartlyDeliveredEnrollmentAsync(SchedulingStore store, UserId member, bool canceled)
    {
        ArgumentNullException.ThrowIfNull(store);
        var (session, calendar) = Sessions.PublishedOverTwoDays();
        var enrollment = Enroll(session, member);
        var days = session.Occurrences.OrderBy(day => day.FirstStart).ToArray();
        var first = AttendanceSheet.Open(session, days[0].Id, [enrollment], days[0].FirstStart).ShouldBeSuccess();
        first.Close(days[0].Schedule.EndsAt).ShouldBeSuccess();
        await using var context = store.OpenSession();
        var sheets = new AttendanceSheetRepository(context);
        sheets.Add(first);
        if (canceled)
        {
            TrainingSessionPlanningDomainService.Cancel(
                session, calendar, Cancellations.ByTheTrainer(days[0].Schedule.EndsAt)).ShouldBeSuccess();
            EnrollmentDomainService.CancelWithItsSession(session, enrollment).ShouldBeSuccess();
        }
        else
        {
            var second = AttendanceSheet.Open(session, days[1].Id, [enrollment], days[1].FirstStart).ShouldBeSuccess();
            second.DeclareNotGiven(NotGivenCause.Other, null, days[1].Schedule.EndsAt).ShouldBeSuccess();
            sheets.Add(second);
            session.Complete([days[0].Id, days[1].Id]).ShouldBeSuccess();
        }

        new TrainerCalendarRepository(context).Add(calendar);
        new TrainingSessionRepository(context).Add(session);
        new EnrollmentRepository(context).Add(enrollment);
        await new SchedulingUnitOfWork(context).SaveChangesAsync();
        return enrollment.Id.Value;
    }

    /// <summary>An on-site seat taken in a session by a verified member.</summary>
    /// <param name="session">The session.</param>
    /// <param name="participant">The member.</param>
    /// <returns>The confirmed enrollment.</returns>
    public static Enrollment Enroll(TrainingSession session, UserId participant)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                Sessions.Title,
                participant,
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}
