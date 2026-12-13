using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate;
using TrainingHub.Shared.Scheduling.Domain.Aggregates.TrainingSessionAggregate.ValueObjects;

namespace TrainingHub.Shared.Scheduling.Domain.Tests.Helpers;

/// <summary>
/// Training sessions in the states the tests start from.
/// </summary>
public static class Sessions
{
    /// <summary>
    /// An empty draft.
    /// </summary>
    public static TrainingSession Draft()
        => TrainingSession.CreateDraft(TrainingSessionId.Generate(), TrainingId.Generate(), UserId.Generate());

    /// <summary>
    /// A draft holding everything publication asks for: one occurrence in thirty days, a delivery
    /// configuration and an open enrollment period.
    /// </summary>
    public static TrainingSession ReadyDraft(DeliveryConfiguration? delivery = null)
    {
        var session = Draft();

        session.ScheduleOccurrence(TrainingOccurrenceId.Generate(), Moments.ScheduleIn(days: 30), Moments.Now)
            .ShouldBeSuccess();
        session.ChangeDelivery(delivery ?? Deliveries.Onsite()).ShouldBeSuccess();
        session.ChangeEnrollmentPeriod(Moments.OpenEnrollment()).ShouldBeSuccess();

        return session;
    }

    /// <summary>
    /// A published session nobody has enrolled in yet.
    /// </summary>
    public static TrainingSession Published(DeliveryConfiguration? delivery = null)
    {
        var session = ReadyDraft(delivery);

        session.Publish(Moments.Now).ShouldBeSuccess();

        return session;
    }

    /// <summary>
    /// A published session with one seat taken, so its schedule is frozen.
    /// </summary>
    public static TrainingSession WithAnEnrollment(DeliveryConfiguration? delivery = null)
    {
        var session = Published(delivery);
        var choice = session.Delivery!.Mode == DeliveryMode.Remote ? DeliveryChoice.Remote : DeliveryChoice.Onsite;

        session.ReserveSeat(choice, Moments.Now).ShouldBeSuccess();

        return session;
    }

    /// <summary>
    /// The identifier of the only occurrence of a session built by this class.
    /// </summary>
    public static TrainingOccurrenceId OnlyOccurrenceId(this TrainingSession session)
        => session.Occurrences.Single().Id;
}
