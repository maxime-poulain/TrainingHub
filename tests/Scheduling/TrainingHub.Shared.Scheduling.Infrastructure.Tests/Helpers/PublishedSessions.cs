using TrainingHub.Shared.Scheduling.Domain;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.EnrollmentAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;
using TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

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
        TrainingSessionPlanningDomainService.ScheduleOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days), Moments.Now)
            .ShouldBeSuccess();
        session.ChangeDelivery(Deliveries.Onsite()).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();
        session.PublishOnOffer(Moments.Now).ShouldBeSuccess();

        return session;
    }

    /// <summary>An on-site seat taken in a session by a verified member.</summary>
    /// <param name="session">The session.</param>
    /// <param name="participant">The member.</param>
    /// <returns>The confirmed enrollment.</returns>
    public static Enrollment Enroll(TrainingSession session, UserId participant)
        => EnrollmentDomainService.EnrollAsync(
                session,
                EnrollmentId.Generate(),
                participant,
                null,
                DeliveryChoice.Onsite,
                new ParticipantVerifications(),
                new EnrollmentQuestions(),
                Moments.Now)
            .GetAwaiter().GetResult()
            .ShouldBeSuccess();
}
