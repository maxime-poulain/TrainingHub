using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainerCalendarAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Training sessions in the states the tests start from, each with the calendar of its trainer.
/// </summary>
public static class Sessions
{
    /// <summary>
    /// An empty draft, and the empty calendar of its trainer.
    /// </summary>
    public static PlannedSession Draft()
        => DraftFor(TrainerCalendar.OpenFor(TrainerId.Generate()));

    /// <summary>
    /// An empty draft of the trainer whose calendar is given, so that several sessions can share it.
    /// </summary>
    public static PlannedSession DraftFor(TrainerCalendar calendar)
        => new(TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), calendar.Id, null), calendar);

    /// <summary>
    /// A draft holding everything publication asks of the session itself: one occurrence in thirty
    /// days, a delivery configuration, an open enrollment period and a minimum of two participants.
    /// </summary>
    public static PlannedSession ReadyDraft(DeliveryConfiguration? delivery = null, TrainingId? training = null, OccurrenceSchedule? schedule = null)
    {
        var calendar = TrainerCalendar.OpenFor(TrainerId.Generate());
        var session = TrainingSession.CreateDraft(TrainingSessionId.Generate(), training ?? TrainingId.Generate(), calendar.Id, null);

        TrainingSessionPlanningDomainService.PlanOccurrence(
                session, calendar, TrainingOccurrenceId.Generate(), schedule ?? Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        TrainingSessionPlanningDomainService.ChangeDelivery(session, calendar, delivery ?? Deliveries.Onsite(), Moments.Now).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment(), Moments.Now).ShouldBeSuccess();
        session.ChangeMinimumParticipants(MinimumParticipants.Create(2).ShouldBeSuccess()).ShouldBeSuccess();
        session.ChangePrice(Prices.Standard).ShouldBeSuccess();

        return new PlannedSession(session, calendar);
    }

    /// <summary>An afternoon session fifteen minutes after the usual morning class.</summary>
    public static PlannedSession InCharleroi()
    {
        var start = Moments.ScheduleIn(30).EndsAt.AddMinutes(15);
        var location = TrainingLocation.Create(PostalAddress.Create("Quai Arthur Rimbaud 1", "6000", "Charleroi")
            .ShouldBeSuccess()).ShouldBeSuccess();
        var delivery = DeliveryConfiguration.Create(DeliveryMode.Hybrid, location, Deliveries.Seats(8), Deliveries.RemoteRoom())
            .ShouldBeSuccess();
        var planned = ReadyDraft(delivery, schedule: OccurrenceSchedule.Create(start, start.AddHours(2)).ShouldBeSuccess());
        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();
        return planned;
    }

    /// <summary>
    /// A published session nobody has enrolled in yet.
    /// </summary>
    public static PlannedSession Published(DeliveryConfiguration? delivery = null)
    {
        var planned = ReadyDraft(delivery);

        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();

        return planned;
    }

    /// <summary>
    /// A published session of two days, thirty and thirty-one days from <see cref="Moments.Now"/>,
    /// which nobody has enrolled in yet.
    /// </summary>
    /// <param name="delivery">The delivery, hybrid when omitted.</param>
    /// <returns>The session and its trainer's calendar.</returns>
    public static PlannedSession PublishedOverTwoDays(DeliveryConfiguration? delivery = null)
    {
        var planned = ReadyDraft(delivery ?? Deliveries.Hybrid());

        TrainingSessionPlanningDomainService.PlanOccurrence(
                planned.Session, planned.Calendar, TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 31), Moments.Now)
            .ShouldBeSuccess();
        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();

        return planned;
    }

    /// <summary>
    /// A published hybrid session of one class a week, the first thirty days from <see cref="Moments.Now"/>,
    /// which nobody has enrolled in yet.
    /// </summary>
    /// <param name="weeks">How many classes it has.</param>
    /// <returns>The session and its trainer's calendar.</returns>
    public static PlannedSession PublishedWeekly(int weeks = 5)
    {
        var planned = ReadyDraft(Deliveries.Hybrid());
        for (var week = 1; week < weeks; week++)
        {
            TrainingSessionPlanningDomainService.PlanOccurrence(planned.Session, planned.Calendar,
                TrainingOccurrenceId.Generate(), Moments.ScheduleIn(30 + (7 * week)), Moments.Now).ShouldBeSuccess();
        }

        planned.Session.PublishOnOffer(planned.Calendar, Moments.Now).ShouldBeSuccess();
        return planned;
    }

    /// <summary>
    /// A published session with one seat taken, so its schedule is frozen.
    /// </summary>
    public static PlannedSession WithAnEnrollment(DeliveryConfiguration? delivery = null)
    {
        var planned = Published(delivery);
        var choice = planned.Session.Delivery!.Mode == DeliveryMode.Remote ? DeliveryChoice.Remote : DeliveryChoice.Onsite;

        planned.Session.ReserveSeat(choice, Moments.Now).ShouldBeSuccess();

        return planned;
    }

    /// <summary>
    /// The identifier of the only occurrence of a session built by this class.
    /// </summary>
    public static TrainingOccurrenceId OnlyOccurrenceId(this TrainingSession session)
        => session.Occurrences.Single().Id;
}
